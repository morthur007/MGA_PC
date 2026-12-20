// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void Cancel()
    {
        var c = new CancellationTokenSource();
        try
        {
            DifferentialEvolution.Optimize(Synthetic.Route(false), 9, 80, c.Token, p => { if (p.Generation == 2) c.Cancel(); });
        }
        catch (OperationCanceledException) { return; }
        throw new Exception("Did not cancel");
    }
    [Test]
    public void BudgetAndRanking()
    {
        var p = new MgaProblem(Synthetic.Route(false).Bodies, 300);
        That(p.Evaluate(new double[] { 0, 232, 134 }).Valid, Is.False);
        Near(new Score(0, 10000).CompareTo(new Score(.01, 0)), -1);
    }
    static void Search(bool rss)
    {
        var p = Synthetic.Route(rss);
        Score initial = default;
        var a = DifferentialEvolution.Optimize(p, 42, report: v => { if (v.Generation == 0) initial = v.Best; });
        var b = DifferentialEvolution.Optimize(p, 42);
        That(a.Score.Valid && a.Score.DeltaV < initial.DeltaV, Is.True);
        Near(a.Score.DeltaV, b.Score.DeltaV, 0);
        for (int i = 0; i < a.X.Length; i++)
            Near(a.X[i], b.X[i], 0);
    }
    [Test] public void Stock() => Search(false);
    [Test] public void RSS() => Search(true);
    [Test]
    public void RepeatedBody()
    {
        var b = Synthetic.Route(false).Bodies;
        var p = new MgaProblem(new[] { b[0], b[1], b[0], b[2] });
        double period = 2 * Math.PI * Math.Sqrt(Math.Pow(b[0].Axis, 3) / p.Mu);
        That(p.Upper[2] >= period, Is.True);
    }
    [Test]
    public void HotPath()
    {
        var p = Synthetic.Route(false);
        var x = DifferentialEvolution.Optimize(p, 42).X;
        var proxy = new MgaProblem(p.Bodies, model: CostModel.PyKep);
        That(proxy.Evaluate(x).DeltaV > p.Evaluate(x).DeltaV, Is.True);
        long before = GC.GetAllocatedBytesForCurrentThread();
        double sum = 0;
        for (int i = 0; i < 1024; i++)
            sum += p.Evaluate(x).DeltaV;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        That(sum > 0, Is.True);
        Near(bytes, 0);
    }
}
