def patch(s):
 # Per-worker problem instance fixed for one route only. Match bitwise.
 s=s.replace("        Sample[] samples;", """        struct Joint {
            public Vec3d input,output;
            public double miss,cost;
            public bool ready;
        }
        Joint[] joints;
        static bool Same(Vec3d a,Vec3d b) =>
            BitConverter.DoubleToInt64Bits(a.X)==BitConverter.DoubleToInt64Bits(b.X) &&
            BitConverter.DoubleToInt64Bits(a.Y)==BitConverter.DoubleToInt64Bits(b.Y) &&
            BitConverter.DoubleToInt64Bits(a.Z)==BitConverter.DoubleToInt64Bits(b.Z);
        internal void Incremental() {
            if(Model!=CostModel.Oberth || Lower.Length!=Bodies.Length || PairIndex!=0)
                throw new InvalidOperationException();
            PrepareSearch();
            joints=new Joint[128*Bodies.Length];
        }
        Sample[] samples;""")
 s=s.replace("samples == null\n                        ? Flyby.Radius","samples == null || joints!=null\n                        ? Flyby.Radius")
 start=s.index("                    double miss;",s.index("internal Score Evaluate"))
 end=s.index(";",s.index("dv += Model",start))+1
 old=s[start:end].replace("violation += miss;","").replace("dv += Model","double flyby = Model")
 s=s[:start]+"""                    int key=joints==null?0:128*i+(Slot(vin.X)^Slot(vout.Y));
                    if(joints!=null && joints[key].ready && Same(joints[key].input,vin) && Same(joints[key].output,vout)){
                        violation+=joints[key].miss;
                        dv+=joints[key].cost;
                    }else{
"""+old+"""
                        violation+=miss;dv+=flyby;
                        if(joints!=null)joints[key]=new Joint{input=vin,output=vout,miss=miss,cost=flyby,ready=true};
                    }"""+s[end:]
 return s
