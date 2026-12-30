// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.IO;
using UnityEngine;
namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        FlightPlan source;
        public EjectionPlan Aligned
        {
            get; private set;
        }
        public bool CorrectionRequested
        {
            get; private set;
        }
        public bool All
        {
            get; private set;
        }
        public bool Active(FlightPlan p) => source == p;
        public string LastInsertion { get; private set; } = "null";
        static string Snapshot(PatchStamp[] items) => "[" + string.Join(",", items.Select(x => Json.Obj(
            "body", Json.Quote(x.Body), "start", Json.Number(x.Start), "end", Json.Number(x.Until), "pe", Json.Number(x.Pe),
            "r", Json.Vector(x.Entry.R), "v", Json.Vector(x.Entry.V), "endR", Json.Vector(x.Before.R), "endV", Json.Vector(x.Before.V)))) + "]";
        public FlightNode[] Schedule => scheduled;
        public Action<FlightPlan> Dump;
        readonly System.Collections.Generic.List<ManeuverNode> owned = new System.Collections.Generic.List<ManeuverNode>();
        FlightNode[] scheduled;
        bool blocked;
        // Node-local components are stable even when KSP rebuilds the reference patch.
        readonly System.Collections.Generic.List<Vector3d> components = new System.Collections.Generic.List<Vector3d>();
        void VerifyOwned()
        {
            if (ship == null || ship.patchedConicSolver == null || ship.patchedConicSolver.maneuverNodes == null)
                throw new InvalidOperationException("Solver indisponível");
            var live = ship.patchedConicSolver.maneuverNodes.Where(n=>!IsProbe(n)).ToList();
            if (live.Count != owned.Count)
                throw new InvalidOperationException($"Quantidade de nós {live.Count}, esperados {owned.Count}");
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i] == null || live[i] != owned[i])
                    throw new InvalidOperationException($"Nó {i} substituído");
                double dt = live[i].UT - scheduled[i].ut;
                double dv = (live[i].DeltaV - components[i]).magnitude;
                if (!(Math.Abs(dt) <= .001 && dv <= 1e-5))
                    throw new InvalidOperationException($"Nó {i} editado dtS={dt:R} dvMps={dv:R}");
            }
        }
        Vessel ship;
        int next, frames, count;
        bool chain;
        public string Status = "";
        public static string FileName(bool legacy) => Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "MGA_PC", legacy ? "ejection.json" : "flightplan.json"));
        public static FlightPlan Load(bool legacy)
        {
            var file = FileName(legacy);
            try
            {
                if (new FileInfo(file).Length > 262144)
                    throw new InvalidDataException("arquivo excede 256 KiB");
                string raw = File.ReadAllText(file);
                PlanJson.Validate(raw, file, legacy);
                var full = legacy ? null : JsonUtility.FromJson<FlightPlan>(raw);
                var p = legacy ? JsonUtility.FromJson<EjectionPlan>(raw) : full.departure;
                var v = FlightGlobals.ActiveVessel;
                var b = v.orbit.referenceBody;
                try
                {
                    p.Check(v.vesselName, b.bodyName, b.referenceBody.bodyName, Planetarium.GetUniversalTime(), b.gravParameter, b.sphereOfInfluence);
                }
                catch (ArgumentException ex)
                {
                    int line = 1;
                    if (ex.ParamName != null)
                    {
                        var index = raw.IndexOf("\"" + ex.ParamName + "\"", StringComparison.Ordinal);
                        for (int i = 0; i < index; i++)
                            if (raw[i] == '\n')
                                line++;
                    }
                    throw new InvalidDataException("linha " + line + " " + ex.Message, ex);
                }
                if (!legacy)
                {
                    if (full.nodes.Length == 0 || full.nodes[0].ut != p.ut || full.nodes[0].body != p.body ||
                        (EjectionPlan.Read(full.nodes[0].burn) - EjectionPlan.Read(p.burn)).Norm > 1e-6)
                        throw new InvalidDataException("nodes[0] difere de departure");
                    return full;
                }
                return new FlightPlan { departure = p, nodes = new[] { new FlightNode { kind = "Ejection", ut = p.ut, body = p.body, burn = p.burn } }, encounters = new Encounter[0] };
            }
            catch (Exception e) { throw new InvalidDataException(file + " — " + e.Message, e); }
        }
        public static double Duration(Vessel vessel, double dv)
        {
            if (vessel == null)
                return double.NaN;
            double force = 0, flow = 0;
            foreach (var engine in vessel.FindPartModulesImplementing<ModuleEngines>())
            {
                if (!engine.isOperational || !engine.EngineIgnited || !(engine.realIsp > 0))
                    continue;
                double f = engine.maxThrust * engine.thrustPercentage * .01;
                force += f;
                flow += f / engine.realIsp;
            }
            return FlightPlan.BurnSeconds(vessel.GetTotalMass(), force, force / flow, dv);
        }
        public void Stop()
        {
            EncounterWarning=null;
            ClearProbes();
            source = null;
            ship = null;
            owned.Clear();
            components.Clear();
            scheduled = null;
            Aligned = null;
            previous = null;
            verified = null;
            Drifted = false;
            rebuildOrbit = null;
            LastInsertion = "null";
            next = count = frames = 0;
            blocked = All = false;
            Status = "";
            chain = false;
            ManualEjection.OnExit = null;
        }
        public double Threshold { get; private set; } = NodeFrame.DefaultThreshold;
        bool FinalCorrection(FlightNode n) => source.plane.aim != 0 && n.ut > source.boundaries[source.boundaries.Length-2].ut;

        internal static bool MatchesPlane(FlightPlan plan,int leg,Orbit orbit)
        {
            if (!plan.plane.Applies(leg,plan) || plan.plane.aim==0) return true;
            var state=KspOrbitAdapter.At(orbit,orbit.StartUT);
            return state.R.Cross(state.V).Normalized().Dot(plan.plane.Incoming()) >= Math.Cos(Math.PI/1800);
        }

        public void Apply(FlightPlan plan, bool all, bool tcm, double minimum)
        {
            if (!ManualEjection.Armed)
                throw new InvalidOperationException("Aguarde a nave ativa");
            var v = FlightGlobals.ActiveVessel;
            if (v == null)
                throw new InvalidOperationException("Sem nave ativa");
            ManeuverNodeAdapter.RequireRails(v);
            if (plan == source && ship == v && count > 0 && v.patchedConicSolver.maneuverNodes.Count(n=>!IsProbe(n)) == count)
            {
                if (blocked || frames < 5)
                    throw new InvalidOperationException("Revise patches e nós alterados");
                if (next >= scheduled.Length)
                    throw new InvalidOperationException("Fim do plano");
                chain = All = all;
                singleStep = !all;
                frames = 4;
                return;
            }
            if (plan.version != 2 || plan.nodes.Length == 0 || plan.nodes[0].kind != "Ejection")
                throw new InvalidDataException("nodes[0] precisa ser Ejection");
            double last = 0;
            foreach (var n in plan.nodes)
            {
                double magnitude=EjectionPlan.Read(n.burn).Norm;
                if (!(n.ut > last && MathCompat.IsFinite(magnitude) && (magnitude > 0 || n.kind=="Flyby")))
                    throw new InvalidDataException("nodes.ut/burn inválido");
                last = n.ut;
            }

            NodeFrame.NeedsCorrection(0, minimum);
            Threshold = minimum;
            var aligned = ManualEjection.CreateOne(plan.departure);
            ship = v;
            source = plan;
            LastInsertion = "null";
            Aligned = aligned;
            CorrectionRequested = tcm;
            blocked = false;
            owned.Clear();
            owned.Add(ship.patchedConicSolver.maneuverNodes[0]);
            prefixFloor = owned[0].UT - .001;
            components.Clear();
            components.Add(owned[0].DeltaV);
            double seconds = Duration(v, EjectionPlan.Read(aligned.burn).Norm);
            if (MathCompat.IsFinite(seconds))
                Debug.Log($"[MGA_PC] referência iniciar queima UT={aligned.ut - seconds / 2:R} nó impulsivo UT={aligned.ut:R}");
            scheduled = (FlightNode[])plan.nodes.Clone();
            scheduled[0] = new FlightNode { kind = "Ejection", body = aligned.body, burn = aligned.burn, ut = aligned.ut };
            chain = All = all;
            count = next = 1;
            frames = 0;
            RememberGeneration();
            Status = "Ejeção criada. Aguardando SOI";
            ManualEjection.OnExit = (end, state) =>
            {
                Status = $"Saída dt={end - aligned.exitUT:F5}s dr={(state.R - EjectionPlan.Read(aligned.exitPosition)).Norm:F2}m dv={(state.V - EjectionPlan.Read(aligned.exitVelocity)).Norm:F6}m/s";
                if (tcm && plan.encounters.Length > 0 && !(plan.plane.aim!=0 && plan.encounters.Length==1))
                {
                    try
                    {
                        if (plan.nodes.Skip(1).Any(n => n.ut < plan.encounters[0].ut))
                            throw new ArgumentException("TCM requer primeira perna balística");
                        var target = FlightGlobals.Bodies.Single(b => b.bodyName == plan.encounters[0].body);
                        AlignFrame(plan);
                        var entry = plan.boundaries.First(b => b.side == "entry");
                        var origin = KspBodySnapshot.Capture(v.orbit.referenceBody, end);
                        var solar = new StateVector(origin.Epoch.R + state.R, origin.Epoch.V + state.V);
                        Vec3d? Evaluate(double time)
                        {
                            if (KeplerPropagator.Propagate(solar, origin.CentralMu, time - end, out var current) != SolverStatus.Success)
                                return null;
                            return plan.plane.Aim(plan,current, origin.CentralMu, time, entry, target.gravParameter, plan.departure.epochs[1]);
                        }
                        if (!CourseCorrection.Select(Planetarium.GetUniversalTime(), end, entry.ut, TcmBudget, minimum, Evaluate,
                            out var correctionUT, out var correction, out var reason))
                        {
                            Status += " | " + reason;
                            Debug.Log("[MGA_PC] " + Status);
                            return;
                        }
                        var live = Current(v.patchedConicSolver.flightPlan).FirstOrDefault(o=>o.referenceBody==target &&
                            o.StartUT>end && o.StartUT<plan.departure.epochs[1] && o.patchStartTransition!=Orbit.PatchTransitionType.MANEUVER);
                        double safe = Search.PeriapsisSafety.ComputeSafePeriapsisRadius(KspBodySnapshot.Capture(target,end));
                        bool optional = TcmCheck.OptionalTrim("TCM",plan.encounters.Length==1,false,live?.PeR,safe);
                        if (optional && TcmCheck.IsOnTarget(live.PeR,plan.encounters[0].pe,safe,target.Radius,out _,true))
                        {
                            Status += " | " + MgaLoc.T("No alvo — nenhuma correção necessária.");
                            return;
                        }
                        if (TcmCheck.SkipTrim(optional,correction.Norm))
                        {
                            Status += " | " + MgaLoc.T("Ajuste de chegada abaixo do mínimo. Confira a órbita.");
                            return;
                        }
                        Status += $" TCM calculada {correction.Norm:F7}m/s";
                        {
                            var list = scheduled.ToList();
                            list.Insert(1, new FlightNode { kind = "TCM", body = plan.departure.parent, ut = correctionUT, burn = FlightPlan.V(correction) });
                            scheduled = list.ToArray();
                            Status += chain ? " • TCM na fila" : " • TCM pendente, clique Apply Next";
                        }
                    }
                    catch (Exception e) { blocked = true; chain = false; Status += " " + e.Message; }
                }
                Debug.Log("[MGA_PC] " + Status);
            };
        }
        void LogIncoming(string label)
        {
            if (source.encounters.Length == 0)
                return;
            var expected = source.encounters[0];
            var patch = ship.patchedConicSolver.flightPlan.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == expected.body && o.StartUT > Aligned.exitUT);
            string detail = patch == null ? "sem patch" : $"actualPe={patch.PeR:R} expectedPe={expected.pe:R} dtS={patch.StartUT - expected.ut:R}";
            Debug.Log($"[MGA_PC] {label} {expected.body} {detail}");
        }
        PatchStamp[] previous;
        PatchStamp[] Prefix(double ut)
        {
            // The first post-ejection arc is the first stable boundary of interest.
            var arcs = ship.patchedConicSolver.flightPlan.Where(o => o != null && o.referenceBody != null && o.StartUT >= prefixFloor && o.StartUT < ut).ToArray();
            return arcs.Select(o =>
            {
                double end = o.patchEndTransition == Orbit.PatchTransitionType.FINAL ? ut : Math.Min(o.EndUT, ut);
                return new PatchStamp(o.referenceBody.bodyName, o.StartUT, o.PeR, end, KspOrbitAdapter.At(o, o.StartUT), KspOrbitAdapter.At(o, end), o.referenceBody.gravParameter);
            }).ToArray();
        }
        void ValidateInserted(Orbit originalOrbit, double ut, StateVector reference)
        {
            var n = scheduled[next - 1];
            var node = owned.Last();
            VerifyOwned();
            var patch = node.patch;
            if (patch == null || patch.referenceBody.bodyName != n.body || node.nextPatch == null)
                throw new InvalidOperationException("Patch real ausente ou corpo incorreto para " + n.kind);
            var current = KspOrbitAdapter.At(ship.orbit, ut);
            bool identical = ReferenceEquals(originalOrbit, ship.orbit) && Planetarium.GetUniversalTime() == ut &&
                (current.R - reference.R).NormSq == 0 && (current.V - reference.V).NormSq == 0;
            Debug.Log($"[MGA_PC] synchronous UT={ut:R} sameVesselOrbit={identical} packed={ship.packed}");
            var after = Prefix(n.ut);
            LastInsertion = Json.Obj("kind", Json.Quote(n.kind), "nodeUT", Json.Number(n.ut), "packed", ship.packed ? "true" : "false",
                "ut", Json.Number(ut), "afterUT", Json.Number(Planetarium.GetUniversalTime()), "identical", identical ? "true" : "false",
                "beforeR", Json.Vector(reference.R), "beforeV", Json.Vector(reference.V), "afterR", Json.Vector(current.R), "afterV", Json.Vector(current.V),
                "before", Snapshot(previous), "after", Snapshot(after));
            if (!identical)
                throw new InvalidOperationException("Estado da nave mudou durante a inserção. Cadeia pausada sem rollback.");
            bool stable = previous.Length == after.Length;
            for (int i = 0; i < Math.Min(after.Length, previous.Length); i++)
            {
                bool ok = previous[i].Matches(after[i], out string detail);
                stable &= ok;
                Debug.Log($"[MGA_PC] prefix {n.kind} {detail} stable={ok}");
            }
            var burn = EjectionPlan.Read(n.burn);
            var actual = KspOrbitAdapter.FromWorld(node.GetBurnVector(patch));
            var c = node.DeltaV;
            var reconstructed = new NodeFrame(KspOrbitAdapter.At(patch, n.ut)).Decode(new Vec3d(c.x, c.y, c.z));
            double err = (actual - burn).Norm, projection = (reconstructed - burn).Norm;
            var line = $"{n.kind} {n.body} UT={node.UT:R} dv={burn.Norm:R} errorMps={err:G7} frameErrorMps={projection:G7} prefixStable={stable}";
            Debug.Log("[MGA_PC] verificação " + line);
            Status += " | " + line;
            string safety=n.kind=="Circularize" ? LunarFlight.CircleIssue(node.nextPatch,source.CircleRadius) :
                n.kind=="Capture" || n.kind=="Flyby" ? UnsafePatch(node.nextPatch) : null;
            if (safety!=null || !stable || !(err <= 1e-4 && projection <= 1e-4))
            {
                blocked = true;
                chain = false;
                Dump?.Invoke(source);
                // Undo this insertion only. Never edit a predecessor or an externally changed node.
                VerifyOwned();
                node.RemoveSelf();
                owned.RemoveAt(owned.Count - 1);
                components.RemoveAt(components.Count - 1);
                count--;
                next--;
                var restored = Prefix(n.ut);
                bool recovered = previous.Length == restored.Length;
                for (int i = 0; i < Math.Min(previous.Length, restored.Length); i++)
                    recovered &= previous[i].Matches(restored[i], out _);
                throw new InvalidOperationException(safety ?? $"{n.kind} removido por divergência. Patches recuperados={recovered}");
            }
        }
        // Keep values only. KSP may mutate Orbit objects in place on the next rebuild.
        PatchStamp[] verified;
        double verifiedUntil;
        StateVector departureState;
        internal bool Drifted { get; private set; }
        internal string rebuildOrbit;
        partial void RecordRebuild();
        void RememberGeneration()
        {
            Drifted = false;
            RecordRebuild();
            verifiedUntil = scheduled[Math.Min(next, scheduled.Length - 1)].ut;
            verified = Prefix(verifiedUntil);
            departureState = KspOrbitAdapter.At(ship.orbit, scheduled[0].ut);
        }

        internal static bool SameGeneration(StateVector baseline, StateVector live, PatchStamp[] prior,
            PatchStamp[] current, out string reason)
        {
            double dr = (baseline.R - live.R).Norm, dv = (baseline.V - live.V).Norm;
            reason = FormattableString.Invariant($"departureDrM={dr:R} departureDvMps={dv:R} arcs={prior.Length}/{current.Length}");
            if (!(dr <= .001 && dv <= 1e-6) || prior.Length != current.Length) return false;
            for (int i = 0; i < prior.Length; i++)
            {
                var a = prior[i];
                var b = current[i];
                // Compare at the same UT, including shifts too small for the rollback guard.
                if (!a.Matches(b, out reason) || Math.Abs(a.Pe - b.Pe) > .1 ||
                    Math.Abs(a.Start - b.Start) > .001 || Math.Abs(a.Until - b.Until) > .001 ||
                    !CloseAt(b.Entry, a.Entry, a.Mu, b.Start - a.Start) ||
                    !CloseAt(b.Before, a.Before, a.Mu, b.Until - a.Until))
                    return false;
            }
            return true;
        }
        static bool CloseAt(StateVector current, StateVector baseline, double mu, double dt) =>
            KeplerPropagator.Propagate(baseline, mu, dt, out var at) == SolverStatus.Success &&
            (current.R - at.R).Norm <= .1 && (current.V - at.V).Norm <= 1e-5;

        void CheckGeneration()
        {
            if (verified == null) return;
            try
            {
                if (SameGeneration(departureState, KspOrbitAdapter.At(ship.orbit, scheduled[0].ut),
                    verified, Prefix(verifiedUntil), out var detail)) return;
                Debug.LogWarning("[MGA_PC] upstream drift " + detail);
            }
            catch (Exception e) { Debug.LogWarning("[MGA_PC] upstream check " + e.Message); }
            Drifted = blocked = true;
            chain = false;
            throw new InvalidOperationException(MgaLoc.T("Órbita mudou entre nós. Use warp orbital e reaplique a cadeia."));
        }
        void AddNext()
        {
            if (!ManualEjection.Armed || ship != FlightGlobals.ActiveVessel || ManualEjection.Waiting)
                throw new InvalidOperationException("Gate desarmado, nave trocada ou saída ainda pendente");
            VerifyOwned();
            var solver = ship.patchedConicSolver;
            solver.UpdateFlightPlan();
            RecordRebuild();
            VerifyOwned();
            CheckGeneration();
            var originalOrbit = ship.orbit;
            double ut = Planetarium.GetUniversalTime();
            var reference = KspOrbitAdapter.At(originalOrbit, ut);
            AlignFrame(source);
            var n = Correct(scheduled[next]);
            var dsm = source.resonantPair > 0 && n.kind == "DSM";
            var patches = ship.patchedConicSolver.flightPlan;
            var patch = (dsm ? Current(patches) : patches).LastOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == n.body && o.StartUT <= n.ut && (o.EndUT >= n.ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
            if (patch == null || n.ut <= Planetarium.GetUniversalTime() || n.ut <= owned.Last().UT)
                throw new InvalidOperationException("Sem patch válido para " + n.kind + " em " + n.body);
            if (dsm)
                n = TargetDsm(source, n, KspOrbitAdapter.At(patch,n.ut),patch.referenceBody.gravParameter);
            if (n.kind == "TCM")
            {
                var final = FinalCorrection(n);
                var at = final ? source.encounters.Last() : source.encounters[0];
                double lower = final ? source.boundaries[source.boundaries.Length-2].ut : Aligned.exitUT;
                var observed = solver.flightPlan.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == at.body && o.StartUT > lower);
                if (!CourseCorrection.Allowed(Planetarium.GetUniversalTime(), n.ut, Math.Min(at.ut, observed?.StartUT ?? at.ut)))
                    throw new InvalidOperationException("TCM fora da janela futura. Re-sincronize.");
            }
            if (n.kind == "TCM")
                LogIncoming("antes da TCM");
            var burn = EjectionPlan.Read(n.burn);
            previous = Prefix(n.ut);
            if (previous.Length == 0 || previous.Last().Body != n.body)
                throw new InvalidOperationException("Prefixo incompleto para " + n.kind);
            var node = ManeuverNodeAdapter.Add(ship, n.ut, burn, patch);
            scheduled[next] = n;
            owned.Add(node);
            components.Add(node.DeltaV);
            count++;
            next++;
            frames = 0;
            Debug.Log($"[MGA_PC] nó criado {n.kind} {n.body} UT={node.UT:R}");
            try
            {
                ValidateInserted(originalOrbit, ut, reference);
                if (!blocked) RememberGeneration();
            }
            catch (Exception e) { blocked = true; chain = false; Status += " | " + e.Message; Debug.LogWarning("[MGA_PC] " + e.Message); }
        }
        public void Tick()
        {
            ManualEjection.CheckPatch();
            if (source == null)
                return;
            if (ship == null || ship != FlightGlobals.ActiveVessel || ship.patchedConicSolver == null)
            {
                Stop();
                return;
            }
            if (ServiceProbes(Planetarium.GetUniversalTime())) return;
            if (ManualEjection.Waiting || ++frames != 5)
                return;
            // Delayed observation only. No rollback decisions across physics ticks.
            if (!blocked && next > 1)
            {
                var node = owned.Last();
                if (node != null && ship.patchedConicSolver.maneuverNodes.Contains(node) && node.patch != null && node.nextPatch != null)
                {
                    var observed = KspOrbitAdapter.FromWorld(node.GetBurnVector(node.patch));
                    Debug.Log($"[MGA_PC] delayed {scheduled[next - 1].kind} errorMps={(observed - EjectionPlan.Read(scheduled[next - 1].burn)).Norm:G7}");
                }
            }
            if (!blocked && next > 1 && scheduled[next - 1].kind == "TCM")
            {
                LogIncoming("após nó TCM");
                if (source.resonantPair > 0)
                {
                    var warning = CheckReturns(source, ship.patchedConicSolver.flightPlan, 1, out _,1);
                    if (warning != null)
                    {
                        blocked = true;
                        chain = false;
                        Status += " | " + warning;
                    }
                }
            }
            if (!blocked && All && chain && next == scheduled.Length)
            {
                try { VerifyOwned(); CheckGeneration(); }
                catch (Exception e) { blocked = true; chain = false; Status += " | " + e.Message; Debug.LogWarning("[MGA_PC] " + e.Message); }
            }
            Dump?.Invoke(source);
            if (Status.StartsWith("Ejeção criada"))
            {
                blocked = true;
                Status = "Sem patch de saída";
                chain = false;
                return;
            }
            if (chain && next < scheduled.Length)
            {
                try
                {
                    AddNext();
                    return;
                }
                catch (Exception e) { blocked=true; chain = false; Status += " | " + e.Message; Debug.LogWarning("[MGA_PC] " + e.Message); }
            }
            int j = 0;
            foreach (var o in ship.patchedConicSolver.flightPlan)
            {
                if (j >= source.encounters.Length)
                    break;
                var expected = source.encounters[j];
                if (o == null || o.referenceBody == null || o.referenceBody.bodyName != expected.body || o.StartUT <= source.departure.exitUT || o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER)
                    continue;
                var issue=UnsafePatch(o);
                if(issue!=null) { blocked=true; Status+=" | "+issue; Debug.LogWarning("[MGA_PC] "+issue); return; }
                var s = KspOrbitAdapter.At(o, o.StartUT);
                CheckAccuracy(source,j+1,o);
                var detail = $"{expected.body} expectedUT={expected.ut:R} actualUT={o.StartUT:R} dtS={o.StartUT - expected.ut:F4} drM={(s.R - EjectionPlan.Read(expected.position)).Norm:F2} dvMps={(s.V - EjectionPlan.Read(expected.velocity)).Norm:F5} expectedPe={expected.pe:F1} actualPe={o.PeR:F1}";
                Status += "\n" + detail;
                Debug.Log("[MGA_PC] encounter " + detail);
                j++;
            }
            if (!blocked && All && chain && next==scheduled.Length && j==source.encounters.Length)
            {
                monitor=true;
                deadline=0;
                monitorAt=Clock+1;
            }
            // Do not report a missing future encounter after an earlier node failed.
            if (!blocked && chain && next == scheduled.Length && j < source.encounters.Length)
            {
                blocked = true;
                Status += " | Sem patch para " + source.encounters[j].body;
                Debug.LogWarning("[MGA_PC] Sem patch para " + source.encounters[j].body);
            }
        }
    }
}
