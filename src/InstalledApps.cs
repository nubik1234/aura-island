using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private sealed record InstalledApp(string Name, string AppId);
    private Task<InstalledApp[]>? installedApps;
    private DateTimeOffset appsReadAt;

    private Task<InstalledApp[]> GetInstalledApps()
    {
        if (installedApps is not null && DateTimeOffset.Now - appsReadAt < TimeSpan.FromMinutes(5))
            return installedApps;
        appsReadAt = DateTimeOffset.Now;
        var completion = new TaskCompletionSource<InstalledApp[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => completion.SetResult(ReadInstalledApps())) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return installedApps = completion.Task;
    }

    private static InstalledApp[] ReadInstalledApps()
    {
        object? shell = null, folder = null, items = null;
        var results = new List<InstalledApp>();
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return Array.Empty<InstalledApp>();
            shell = Activator.CreateInstance(type);
            if (shell is null) return Array.Empty<InstalledApp>();
            folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            if (folder is null) return Array.Empty<InstalledApp>();
            items = ((dynamic)folder).Items();
            var count = (int)((dynamic)items!).Count;
            for (var index = 0; index < count; index++)
            {
                object? item = null;
                try
                {
                    item = ((dynamic)items!).Item(index);
                    if (item is null) continue;
                    var label = Convert.ToString(((dynamic)item).Name) ?? "";
                    var id = Convert.ToString(((dynamic)item).Path) ?? "";
                    if (label.Length > 0 && id.Length > 0) results.Add(new InstalledApp(label, id));
                }
                catch (COMException) { }
                finally { ReleaseCom(item); }
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or UnauthorizedAccessException or InvalidCastException or
            Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { ReleaseCom(items); ReleaseCom(folder); ReleaseCom(shell); }
        return results.ToArray();
    }

    private static void ReleaseCom(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    private static int SimilarNameScore(string query, string candidate)
    {
        var first = Voice.Normalize(query).Replace(" ", "");
        var second = Voice.Normalize(candidate).Replace(" ", "");
        if (first.Length == 0 || second.Length == 0) return 0;
        if (first == second) return 100;
        if (first.Length < 4 || second.Length < 4) return 0;
        if (first.Length >= 5 && second.StartsWith(first, StringComparison.Ordinal)) return 82;
        var distance = EditDistance(first, second);
        return distance <= (first.Length >= 9 ? 2 : 1) ? 85 - distance * 5 : 0;
    }

    private static int EditDistance(string first, string second)
    {
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        var current = new int[previous.Length];
        for (var row = 1; row <= first.Length; row++)
        {
            current[0] = row;
            for (var col = 1; col <= second.Length; col++)
                current[col] = Math.Min(Math.Min(current[col - 1], previous[col]) + 1,
                    previous[col - 1] + (first[row - 1] == second[col - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[second.Length];
    }

    private async Task<(InstalledApp? App, string[] Options)> FindInstalledApp(string target)
    {
        var ranked = (await GetInstalledApps()).Select(item => (App: item, Score: SimilarNameScore(target, item.Name)))
            .Where(item => item.Score > 0).OrderByDescending(item => item.Score)
            .ThenBy(item => item.App.AppId.Contains('!')).ToArray();
        if (ranked.Length == 0) return (null, Array.Empty<string>());
        var best = ranked[0];
        var options = ranked.Where(item => best.Score - item.Score < 5)
            .GroupBy(item => Voice.Normalize(item.App.Name)).Select(group => group.First().App.Name).Take(4).ToArray();
        return options.Length > 1 ? (null, options) : (best.App, Array.Empty<string>());
    }
}


