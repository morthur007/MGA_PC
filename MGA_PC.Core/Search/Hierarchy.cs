// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using static System.Math;
namespace MGA_PC.Search
{
    public sealed class FamilyStage
    {
        public readonly string Parent, From, To;
        public readonly BodySnapshot[] Family;
        internal FamilyStage(string parent, string from, string to, BodySnapshot[] family)
        {
            Parent = parent;
            From = from;
            To = to;
            Family = family;
        }
    }
    public sealed class Hierarchy
    {
        readonly Dictionary<string, string> parents = new Dictionary<string, string>();
        readonly Dictionary<string, List<BodySnapshot>> children = new Dictionary<string, List<BodySnapshot>>();
        public void Add(string parent, BodySnapshot b)
        {
            if (parent == b.Name)
                throw new ArgumentException();
            parents.Add(b.Name, parent);
            if (!children.TryGetValue(parent, out var list))
                children[parent] = list = new List<BodySnapshot>();
            list.Add(b);
        }
        public BodySnapshot[] Children(string name) => children.TryGetValue(name, out var list) ? list.ToArray() : Array.Empty<BodySnapshot>();
        List<string> Line(string name)
        {
            var result = new List<string>();
            while (name != null)
            {
                if (result.Contains(name))
                    throw new ArgumentException("Ciclo");
                result.Add(name);
                parents.TryGetValue(name, out name);
            }
            return result;
        }
        public FamilyStage[] Stages(string from, string to)
        {
            var a = Line(from);
            var b = Line(to);
            var lca = a.FirstOrDefault(b.Contains) ?? throw new ArgumentException("Raízes distintas");
            var stages = new List<FamilyStage>();
            int i = a.IndexOf(lca), j = b.IndexOf(lca);
            for (int k = 0; k < i - 1; k++)
                stages.Add(new FamilyStage(a[k + 1], a[k], a[k + 1], Children(a[k + 1])));
            stages.Add(new FamilyStage(lca, a[Max(0, i - 1)], b[Max(0, j - 1)], Children(lca)));
            for (int k = j - 2; k >= 0; k--)
                stages.Add(new FamilyStage(b[k + 1], b[k + 1], b[k], Children(b[k + 1])));
            return stages.ToArray();
        }
        public static bool Useful(BodySnapshot b) => b.Soi > 3 * b.Safe && 2 * b.Mu / b.Safe >= .0025 * b.CentralMu / b.Axis;
    }
}
