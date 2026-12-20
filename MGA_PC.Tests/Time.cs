// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void RoundTrip()
    {
        double[] t = { 12.34, 232.2, 23.45, 134.3 };
        var a = TimeEncoding.FromAlpha(TimeEncoding.Alpha(t, out var sum), sum);
        var e = TimeEncoding.FromEta(TimeEncoding.Eta(t, 300), 300);
        for (int i = 0; i < t.Length; i++)
        {
            Near(a[i], t[i]);
            Near(e[i], t[i]);
        }
    }
}
