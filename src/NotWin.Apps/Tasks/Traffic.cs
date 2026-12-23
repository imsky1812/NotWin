using NotWin.Core.Tasks;
using NotWin.Dock;
using NotWin.Native;
using Windows.Networking.Connectivity;

namespace NotWin.Apps.Tasks;

/// <summary>What each program sent and received, as Windows itself counts it. Windows adds to its figures in batches, so they are amounts, never a live rate.</summary>
internal static class Traffic
{
    public static async Task<Dictionary<string, (double Down, double Up)>> Read(TimeSpan back, bool everyNetwork)
    {
        var sum = new Dictionary<string, (double Down, double Up)>(StringComparer.OrdinalIgnoreCase);
        var drives = DriveNames.Read();
        var states = new NetworkUsageStates { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };
        var now = DateTimeOffset.Now;
        var networks = everyNetwork ? NetworkInformation.GetConnectionProfiles() : NetworkInformation.GetInternetConnectionProfile() is { } p ? [p] : [];
        // Windows takes a second or two for each network it remembers, and it may remember dozens: a few at a time.
        await Parallel.ForEachAsync(networks, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (n, _) =>
        {
            try
            {
                var used = await n.GetAttributedNetworkUsageAsync(now - back, now, states);
                lock (sum)
                    foreach (var u in used)
                    {
                        var key = AppKey.OfNetwork(u.AttributionId ?? "", drives);
                        var had = sum.GetValueOrDefault(key);
                        sum[key] = (had.Down + u.BytesReceived, had.Up + u.BytesSent);
                    }
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException or UnauthorizedAccessException) { } // a network without figures
        });
        return sum;
    }
}
