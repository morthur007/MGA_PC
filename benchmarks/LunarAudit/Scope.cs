namespace MGA_PC;
static partial class Study {
    static string filter;
    static bool Allowed(BodySnapshot[] seq){
        if(filter==null||filter=="all"||filter=="short")return true;
        if(filter=="no-repeat")return seq.Distinct().Count()==seq.Length;
        if(filter=="3")return seq.Length<=5;
        if(filter.StartsWith("omit-"))return seq.All(b=>b.Name!=filter.Substring(5));
        if(filter.StartsWith("once-"))return seq.Count(b=>b.Name==filter.Substring(5))<=1;
        if(filter.StartsWith("first-"))return seq.Length<3||seq[1].Name!=filter.Substring(6);
        throw new ArgumentException(filter);
    }
}
