using System.Diagnostics;
using SpaceSim.Core.Demo;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Grobe Leistungsgrenzen: schützt davor, dass ein Feature die Simulation unbemerkt um Größenordnungen verlangsamt.</summary>
public class ScaleTests
{
    readonly ITestOutputHelper _out;
    public ScaleTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void ManyShips_StillSimulateQuickly_AndMaterializeCheaply()
    {
        var u = DemoUniverse.Create();
        u.Rules.MaxTraders = 1_000;
        var sectors = u.Sectors.Keys.ToList();
        for (int i = 0; i < 300; i++)
        {
            var sec = sectors[i % sectors.Count];
            var ship = Core.Content.WorldBuilder.NewShip(u, u.NewShipId(), ShipRole.Trader, 1, sec, 1000, 100);
            u.AddShip(ship);
        }
        var runner = new SimulationRunner();
        runner.Run(u, 200);   // Einschwingen

        // Lastrobuste Messung (andere Testläufe/Agenten belasten die Maschine; Wanduhr-Zeit schwankte 10–17 ms statt ~5):
        //  1. CPU-Zeit des Threads (CLOCK_THREAD_CPUTIME_ID) statt Wanduhr — Warten auf die CPU zählt nicht mit
        //     (Fallback ohne libc: Wanduhr);
        //  2. Minimum aus 3 Wiederholungen à 200 Ticks — Störungen verlängern nur, nie verkürzen; ein echter Mehraufwand
        //     steckt in jeder Wiederholung. Eine echte 2×-Verlangsamung (≈ 10 ms) reißt die Grenze weiterhin.
        double msPerTick = double.MaxValue;
        for (int rep = 0; rep < 3; rep++)
        {
            double t0 = CpuMs();
            runner.Run(u, 200);
            msPerTick = Math.Min(msPerTick, (CpuMs() - t0) / 200);
        }

        double msPerSnapshot = double.MaxValue;
        for (int rep = 0; rep < 3; rep++)
        {
            double t0 = CpuMs();
            for (int i = 0; i < 400; i++) Materializer.Snapshot(u, new SectorId(1 + i % 4), u.Tick + 0.5);
            msPerSnapshot = Math.Min(msPerSnapshot, (CpuMs() - t0) / 400);
        }

        _out.WriteLine($"{u.Ships.Count} Schiffe: {msPerTick:0.00} ms/Tick, Snapshot {msPerSnapshot:0.000} ms");
        Assert.True(msPerTick < 8.0, $"{msPerTick:0.0} ms/Tick bei {u.Ships.Count} Schiffen");   // Budget bei 4 Ticks/s: 250 ms
        Assert.True(msPerSnapshot < 0.5, $"Snapshot {msPerSnapshot:0.000} ms");                   // pro Frame (16 ms) aufgerufen
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct TimeSpec { public long Sec; public long Nsec; }
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "clock_gettime")]
    private static extern int ClockGetTime(int clock, out TimeSpec ts);

    /// <summary>CPU-Zeit des aktuellen Threads in ms (Linux: CLOCK_THREAD_CPUTIME_ID = 3), sonst Wanduhr.</summary>
    private static double CpuMs()
    {
        try { if (OperatingSystem.IsLinux() && ClockGetTime(3, out var ts) == 0) return ts.Sec * 1000.0 + ts.Nsec / 1e6; }
        catch (Exception) { }
        return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }
}
