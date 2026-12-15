using System.Text;
using AlgoLab.Labs.Lab5;
using AlgoLab.Labs.Lab5.Graphs;

var failures = new List<string>();
int checks = 0;
GraphDocument Triangle() => new()
{
    Vertices = [new(1,"A",80,80),new(2,"B",200,80),new(3,"C",320,80)],
    Edges = [new(1,1,2,1,false),new(2,2,3,2,false),new(3,1,3,9,false)]
};
async Task Check(string name, Func<Task> test)
{
    checks++;
    try { await test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failures.Add(name); Console.WriteLine($"FAIL {name}: {e.Message}"); }
}
void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
async Task ReadMst(string json) { using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)); await MstDocument.ReadAsync(stream); }
async Task Reject(string json)
{
    try { await ReadMst(json); }
    catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException) { return; }
    throw new Exception("invalid MST accepted");
}
string MstJson(int[] edges, decimal weight, GraphDocument? graph=null, int start=1) => new MstDocument
{ Graph=graph??Triangle(),TreeEdges=edges,TotalWeight=weight,StartVertex=start }.ToJson();
await Check("valid MST roundtrip", () => ReadMst(MstJson([1,2],3)));
await Check("missing MST fields rejected", () => Reject("{}"));
await Check("partial MST rejected", () => Reject(MstJson([1],1)));
await Check("cyclic MST rejected", () => Reject(MstJson([1,2,3],12)));
await Check("incorrect total rejected", () => Reject(MstJson([1,2],500)));
await Check("nonminimum tree rejected", () => Reject(MstJson([1,3],10)));
await Check("missing start rejected", () => Reject(MstJson([1,2],3,start:999)));
await Check("invalid nested graph rejected", () => Reject(MstJson([],0,new GraphDocument{Vertices=null!})));
await Check("one vertex MST roundtrip", () => ReadMst(MstJson([],0,new GraphDocument{Vertices=[new(1,"A",80,80)]})));
await Check("directed graph rejected by Prim", () => {
    var g=new GraphDocument{Vertices=Triangle().Vertices,Edges=[new(1,2,1,1,true),new(2,2,3,2,false)]};
    try { MstTraversal.Walk(g,1).ToArray(); } catch(InvalidOperationException) { return Task.CompletedTask; }
    throw new Exception("directed graph silently treated as undirected");
});
await Check("Dijkstra handles decimal.MaxValue", () => {
    var g=new GraphDocument{Vertices=Triangle().Vertices,Edges=[new(1,1,2,decimal.MaxValue,true),new(2,2,3,0,true)]};
    var last=DijkstraTraversal.Walk(g,1,3).Last();
    Require(last.Path.SequenceEqual(new[]{1,2,3}),"reachable target reported unreachable");return Task.CompletedTask;
});
await Check("Dijkstra skips overflowing detour", () => {
    var g=new GraphDocument{Vertices=Triangle().Vertices,Edges=[new(1,1,2,1,true),new(2,2,3,decimal.MaxValue,true),new(3,1,3,2,true)]};
    var last=DijkstraTraversal.Walk(g,1,3).Last();Require(last.Path.SequenceEqual(new[]{1,3}),"wrong path");return Task.CompletedTask;
});
await Check("normal Prim and Dijkstra results", () => {
    Require(MstTraversal.Walk(Triangle(),1).Last().TotalWeight==3,"wrong MST weight");
    var last=DijkstraTraversal.Walk(Triangle(),1,3).Last();Require(last.Path.SequenceEqual(new[]{1,2,3}),"wrong path");return Task.CompletedTask;
});
await Check("max-flow example result", () => {
    var result=FordFulkerson.Trace(FlowNetwork.Example()).Last();Require(result.Total==7,"wrong flow");return Task.CompletedTask;
});
await Check("equal-weight alternative MST accepted", () => {
    var g=new GraphDocument{Vertices=Triangle().Vertices,Edges=[new(1,1,2,1,false),new(2,2,3,1,false),new(3,1,3,1,false)]};
    return ReadMst(MstJson([2,3],2,g));
});
await Check("cycle plus isolated vertex rejected", () => {
    var g=new GraphDocument{Vertices=[..Triangle().Vertices,new(4,"D",440,80)],Edges=Triangle().Edges};
    return Reject(MstJson([1,2,3],12,g));
});
await Check("duplicate nested IDs rejected", () => {
    var g=new GraphDocument{Vertices=[new(1,"A",80,80),new(1,"B",200,80)]};
    return Reject(MstJson([],0,g));
});
await Check("Dijkstra handles unreachable and identical endpoints", () => {
    var g=new GraphDocument{Vertices=Triangle().Vertices,Edges=[new(1,1,2,0,true)]};
    Require(DijkstraTraversal.Walk(g,1,3).Last().Path.Length==0,"unexpected path");
    Require(DijkstraTraversal.Walk(g,1,1).Last().Path.SequenceEqual(new[]{1}),"zero path missing");
    return Task.CompletedTask;
});
await Check("Prim uses explicit undirected projection", () => {
    var graph = new GraphDocument
    {
        Vertices = Triangle().Vertices,
        Edges = [new(1, 2, 1, 1, true), new(2, 2, 3, 2, false)]
    };
    Require(MstTraversal.Walk(graph, 1, ignoreDirections: true).Last().TotalWeight == 3, "wrong projection weight");
    return Task.CompletedTask;
});
await Check("Dijkstra and Prim preserve exact sums beyond decimal range", async () => {
    var graph = new GraphDocument
    {
        Vertices = Triangle().Vertices,
        Edges = [new(1, 1, 2, decimal.MaxValue, false), new(2, 2, 3, 1.000000000000000000000000001m, false)]
    };
    const string expected = "79228162514264337593543950336.000000000000000000000000001";
    var path = DijkstraTraversal.Walk(graph, 1, 3).Last();
    Require(path.Distances[2].Distance?.ToString() == expected, "wrong long path length");
    var tree = MstTraversal.Walk(graph, 1).Last();
    Require(tree.TotalWeight.ToString() == expected, "wrong exact MST weight");
    await ReadMst(new MstDocument
    {
        Graph = graph, TreeEdges = tree.TreeEdges, TotalWeight = tree.TotalWeight, StartVertex = 1
    }.ToJson());
});
await Check("300 random graphs: Prim versus Kruskal, Dijkstra versus Bellman-Ford", () => {
    var random=new Random(51104);
    for(int sample=0;sample<300;sample++)
    {
        int n=random.Next(2,9);
        var vertices=Enumerable.Range(1,n).Select(i=>new GraphVertex(i,$"V{i}",40+i*50,100)).ToArray();
        var edges=new List<GraphEdge>();
        for(int i=1;i<=n;i++) for(int j=i+1;j<=n;j++)
            if(j==i+1 || random.NextDouble()<.35) edges.Add(new(edges.Count+1,i,j,random.Next(-10,21),false));
        var graph=new GraphDocument{Vertices=vertices,Edges=edges};
        var parents=Enumerable.Range(0,n+1).ToArray();
        int Root(int x) { while(parents[x]!=x)x=parents[x];return x; }
        decimal expected=0;
        foreach(var edge in edges.OrderBy(e=>e.Weight))
        {
            int a=Root(edge.From),b=Root(edge.To);
            if(a!=b){parents[a]=b;expected+=edge.Weight;}
        }
        var mst=MstTraversal.Walk(graph,random.Next(1,n+1)).Last();
        Require(mst.TreeEdges.Length==n-1 && mst.TotalWeight==expected,$"Prim sample {sample}");
        var arcs=edges.Select(e=>e with{Weight=Math.Abs(e.Weight),Directed=random.Next(2)==0}).ToArray();
        graph=new GraphDocument{Vertices=vertices,Edges=arcs};
        int start=random.Next(1,n+1),target=random.Next(1,n+1);
        var distances=new decimal?[n+1];distances[start]=0;
        for(int pass=0;pass<n-1;pass++) foreach(var e in arcs)
        {
            void Relax(int a,int b){if(distances[a] is decimal d && (distances[b] is null || d+e.Weight<distances[b]))distances[b]=d+e.Weight;}
            Relax(e.From,e.To);if(!e.Directed)Relax(e.To,e.From);
        }
        var result=DijkstraTraversal.Walk(graph,start,target).Last();
        Require(result.Distances.Single(d=>d.Vertex==target).Distance==distances[target],$"Dijkstra sample {sample}");
        Require((result.Path.Length>0)==(distances[target] is not null),$"path sample {sample}");
    }
    return Task.CompletedTask;
});
await Check("100 random networks: flow equals minimum cut", () => {
    var random=new Random(52204);
    for(int sample=0;sample<100;sample++)
    {
        int n=random.Next(2,8);
        var network=new FlowNetwork{Source=1,Sink=n,Vertices=Enumerable.Range(1,n).Select(i=>new FlowVertex(i,$"V{i}",40+i*50,100)).ToList()};
        for(int i=1;i<=n;i++)for(int j=1;j<=n;j++)
            if(i!=j && random.NextDouble()<.3)network.Edges.Add(new(i,j,random.Next(0,16)));
        int minCut=int.MaxValue;
        for(int mask=0;mask<(1<<n);mask++)
        {
            bool In(int v)=>(mask&(1<<(v-1)))!=0;
            if(!In(1)||In(n))continue;
            minCut=Math.Min(minCut,network.Edges.Where(e=>In(e.From)&&!In(e.To)).Sum(e=>e.Capacity));
        }
        var last=FordFulkerson.Trace(network).Last();
        Require(last.Total==minCut,$"max-flow sample {sample}");
        for(int i=0;i<network.Edges.Count;i++) Require(last.Flows[i]>=0&&last.Flows[i]<=network.Edges[i].Capacity,"capacity violated");
        foreach(var v in network.Vertices.Where(v=>v.Id!=1&&v.Id!=n))
            Require(network.Edges.Select((e,i)=>(e,i)).Where(x=>x.e.To==v.Id).Sum(x=>last.Flows[x.i])==network.Edges.Select((e,i)=>(e,i)).Where(x=>x.e.From==v.Id).Sum(x=>last.Flows[x.i]),"flow conservation violated");
    }
    return Task.CompletedTask;
});
Console.WriteLine($"{checks-failures.Count}/{checks} passed");return failures.Count==0?0:1;
