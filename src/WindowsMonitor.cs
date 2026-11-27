using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Aura;

internal static class WindowsMonitor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, ExtendedAvailable;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    internal sealed record Row(int Pid, string ProcessName, string Name, string Load);
    internal sealed record Snapshot(string CpuText, string RamText, Row[] Rows, HashSet<string> Names);
    private static (ulong Idle, ulong Total)? cpuSample;
    private static Dictionary<(int Pid, string Name), double> processSamples = new();
    private static long previousTick;

    internal static string[] ProcessNames()
    {
        var collected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { collected.Add(process.ProcessName); }
                catch (InvalidOperationException) { }
            }
        }
        return collected.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal static Snapshot Read()
    {
        var cpu = "—";
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var total = kernel + user;
            if (cpuSample is { } before && total > before.Total && idle >= before.Idle)
                cpu = Math.Clamp(1 - (double)(idle - before.Idle) / (total - before.Total), 0, 1).ToString("P0");
            cpuSample = (idle, total);
        }
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        var ram = GlobalMemoryStatusEx(ref memory) ? $"{memory.Load}%" : "—";
        var now = Stopwatch.GetTimestamp();
        var elapsed = previousTick != 0 ? Stopwatch.GetElapsedTime(previousTick, now).TotalSeconds : 0;
        var next = new Dictionary<(int Pid, string Name), double>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(Row Value, long Bytes, double Cpu)>();
        var currentSession = Process.GetCurrentProcess();
        var session = currentSession.SessionId;
        currentSession.Dispose();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != session) continue;
                    var name = process.ProcessName;
                    names.Add(name);
                    var label = $"{name}  ·  {process.Id}";
                    long bytes = 0;
                    var used = -1d;
                    try
                    {
                        bytes = process.WorkingSet64;
                        var key = (process.Id, name);
                        var seconds = process.TotalProcessorTime.TotalSeconds;
                        next[key] = seconds;
                        if (elapsed > 0 && processSamples.TryGetValue(key, out var previous) && seconds >= previous)
                            used = Math.Clamp((seconds - previous) / (elapsed * Environment.ProcessorCount), 0, 1);
                    }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                    var usage = used < 0 ? "—" : used.ToString("P1");
                    rows.Add((new Row(process.Id, name, label, $"{usage}   ·   {bytes / (1024 * 1024)} МБ"), bytes, used));
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        previousTick = now;
        processSamples = next;
        return new Snapshot(cpu, ram, rows.OrderByDescending(item => item.Cpu).ThenByDescending(item => item.Bytes)
            .Select(item => item.Value).ToArray(), names);
    }
}


