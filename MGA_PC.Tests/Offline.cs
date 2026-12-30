// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

if(Environment.GetEnvironmentVariable("MGA_B1")=="1"){MGA_PC.Cases.ProfileB();return 0;}
var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
runner.Load(Assembly.GetExecutingAssembly(), new Dictionary<string, object> { ["NumberOfTestWorkers"] = 0 });
var result = runner.Run(new Listener(), TestFilter.Empty);
foreach (var test in Leaves(result))
    {
        if (test.Output.Contains("Scheduler DSM") || test.Output.Contains("Neidon replay") || test.Output.Contains("SAFETY ") || test.Output.Contains("REFIT ") || test.Output.Contains("ARR ") || test.Output.Contains("OUTER ")) Console.Write(test.Output);
        if (test.ResultState.Status != TestStatus.Passed) Console.WriteLine($"{test.Name}: {test.Message} {test.StackTrace}");
    }
static IEnumerable<ITestResult> Leaves(ITestResult node)
{
    if (!node.Test.IsSuite) yield return node;
    else foreach(var child in node.Children)foreach(var item in Leaves(child))yield return item;
}
Console.WriteLine($"NUnit offline {result.PassCount} passed {result.FailCount} failed {result.SkipCount} skipped {result.Duration:F3}s");
return result.PassCount > 0 && result.ResultState.Status == TestStatus.Passed && result.PassCount == result.TotalCount ? 0 : 1;

sealed class Listener : ITestListener
{
    public void TestStarted(ITest test)
    {
    }
    public void TestOutput(TestOutput output)
    {
    }
    public void SendMessage(TestMessage message)
    {
    }
    public void TestFinished(ITestResult result)
    {
        if (result.Test.IsSuite)
            return;
        if (result.Output.StartsWith("ideal ") || result.Output.StartsWith("D1 ")) Console.Error.Write(result.Output);
        Console.WriteLine($"{result.ResultState.Status} {result.Name}");
        if (result.ResultState.Status != TestStatus.Passed)
            Console.WriteLine($"{result.Message}\n{result.StackTrace}");
    }
}
