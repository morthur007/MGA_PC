namespace MGA_PC;
static partial class Study {
    // Count each (source body, date, destination body, date) only once.
    // Use the union of the destination intervals over possible depths.
    static void CountLive(){
        long unique=0,layered=0;
        var cuts=new int[10];var lo=new int[5];var hi=new int[5];
        for(int b=0;b<N;b++){
            int len=calendar[b].Length;
            var count=new int[32][];
            for(int mask=1;mask<32;mask++){
                var c=count[mask]=new int[len+1];
                for(int j=0;j<len;j++)
                    c[j+1]=c[j]+(((calendar[b][j].post>>1)&mask)!=0?1:0);
            }
            foreach(var n in nodes){
                int size=0,depths=0;
                for(int k=0;k<5;k++){
                    if((n.pre&(1<<k))==0||!Range(n,b,k,out lo[k],out hi[k]))continue;
                    cuts[size++]=lo[k];cuts[size++]=hi[k]+1;depths|=1<<k;
                    layered+=count[1<<k][hi[k]+1]-count[1<<k][lo[k]];
                }
                if(size==0)continue;
                Array.Sort(cuts,0,size);
                for(int j=1;j<size;j++){
                    int left=cuts[j-1],right=cuts[j],mask=0;
                    if(left==right)continue;
                    for(int k=0;k<5;k++)
                        if((depths&(1<<k))!=0&&lo[k]<=left&&left<=hi[k])mask|=1<<k;
                    if(mask!=0)unique+=count[mask][right]-count[mask][left];
                }
            }
        }
        Console.WriteLine($"LIVE temporal={unique} layered={layered} MiB8={unique*8.0/1048576:F3}");
    }
}
