def improve(s):
    # The sweep and each 6-point stencil are fixed before the first trial.
    # A failed verification invalidates only one point. Preserve tie order.
    fields=dict(double="score t q angle mp half exit pe ap burn trim drop aimDv post cost",bool="free",Vec3d="r v",StateVector="body back",LambertArc="arc")
    names=" ".join(fields.values()).split()
    start=s.index("                void Try(")
    boundary=s.index("                        double dt = UntilPe",start)
    end=s.index("                        bestAngle = angle;",boundary)+len("                        bestAngle = angle;")
    tail=s.index("                Meter.Attempt(605)",end)
    head=s[:start]
    idx=head.index("        public static")
    struct="""        struct Trial : IComparable<Trial>
        {
            public int serial;
"""+ "".join("            public "+k+" "+v.replace(" ",", ")+";\n" for k,v in fields.items())+"""            public int CompareTo(Trial other)
            {
                int order=score.CompareTo(other.score);
                return order!=0 ? order : serial.CompareTo(other.serial);
            }
        }
        [ThreadStatic] static Trial[] buffer;
"""
    head=head[:idx]+struct+head[idx:]
    head+="""
                var pending=buffer??(buffer=new Trial[605]);
                int count=0;
                double safe=Max(low, PeriapsisSafety.ComputeSafePeriapsisRadius(target,false,margin));
                double directSpeed=Sqrt(prior + 2 * mu / low), circ=Sqrt(mu / low);
"""
    body=s[start:boundary].replace("Max(low, PeriapsisSafety.ComputeSafePeriapsisRadius(target,false,margin))","safe").replace("double directSpeed = Sqrt(prior + 2 * mu / low), circ = Sqrt(mu / low);","").replace("Cos(angle) * front + Sin(angle)","ca * front + sa").replace("var body = cachedTime","double ca=Cos(angle), sa=Sin(angle);\n                        var body = cachedTime")
    names=[n for n in names if n not in ("circ","directSpeed")]
    body+="""                        pending[count]=new Trial { serial=count,
                            """+",\n                            ".join(n+"="+n for n in names)+""" };
                        count++;
                    }
                    catch (ArithmeticException) { }
                }
                bool Validate(ref Trial item)
                {
                    try
                    {
"""+ "".join("                        var "+n+"=item."+n+";\n" for n in names)+s[boundary:end].replace("return;","return false;")+"""
                        return true;
                    }
                    catch(ArithmeticException) { return false; }
                }
                void SelectBatch()
                {
                    if(count>1)Array.Sort(pending,0,count);
                    for(int i=0;i<count;i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        if(Validate(ref pending[i])) break;
                    }
                    count=0;
                }
"""
    rest=s[tail:].replace("Cascade.Current.Trial","SelectBatch(); Cascade.Current.Trial").replace("a * .55);","a * .55);\n                SelectBatch();").replace("if (t == bestT","SelectBatch();\n                    if (t == bestT")
    return head+body+rest
