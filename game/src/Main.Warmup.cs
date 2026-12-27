using System;
using System.Collections.Generic;
using System.Threading;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Getting the stage's shaders ready without freezing the window. Drawing something for the first time makes the engine
/// wait for its shaders, and the whole stage at once can take many seconds on a first start (worst on Intel Macs, where
/// Vulkan runs on top of Metal). So the stage is held back (StageScene.Warmup.cs) while the engine compiles in the
/// background, then comes in a few kinds of piece a frame. At startup the loading screen (Boot.cs) covers it. Later, when a
/// graphics setting needs every shader again (anti-aliasing, glow, render scale; AUTO's pick changes them too), the
/// menu stays up and only the stage behind it goes dark for a moment.
/// </summary>
public partial class Main
{
    private WarmupPace? _warmup;
    private readonly List<long> _warmupProbes = new(); // tasks queued behind the engine's compiles (WorkersFree)
    private long _warmupProbed = -1; // how many compiles were queued when they were
    private double _warmupAt, _warmupLast, _warmupWorst;
    private string _warmedFor = "";

    /// <summary>The loading screen is up: the game underneath hears nothing yet.</summary>
    private bool Loading => _startup != null || (_warmup != null && LoadingScreen.Current != null);

    /// <summary>What decides which versions of the shaders the stage needs.</summary>
    private static string ShaderNeeds(GraphicsConfig g) => $"{g.AntiAliasing}|{g.Glow}|{g.RenderScale == 100}";

    /// <summary>Holds the stage back if these settings need shaders it hasn't drawn with. At startup, and whenever graphics change.</summary>
    private void WarmStage()
    {
        var needs = ShaderNeeds(_graphics);
        if (needs == _warmedFor || ShotRequested || DisplayServer.GetName() == "headless")
        {
            return;
        }

        _warmedFor = needs;
        _warmup = new WarmupPace();
        _warmupProbed = -1;
        _warmupAt = _warmupLast = Time.GetTicksUsec() / 1e6;
        _warmupWorst = 0;
        _stage.HoldBack();
        if (LoadingScreen.Current != null)
        {
            _hud.Visible = false; // its own shaders wait their turn, or drawing the loading screen would wait for them
        }
    }

    private static long CompilesQueued()
    {
        long n = 0;
        foreach (var info in new[]
        {
            RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh,
            RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw,
            RenderingServer.RenderingInfo.PipelineCompilationsSpecialization,
        })
        {
            n += (long)RenderingServer.GetRenderingInfo(info);
        }

        return n;
    }

    private void TickWarmup()
    {
        if (_warmup is not { } pace)
        {
            return;
        }

        if (_phase is Phase.Intro or Phase.Playing && !Loading)
        {
            EndWarmup(); // a song is on: the stage can't wait any longer
            return;
        }

        if (!FramePacer.DrawThisFrame)
        {
            return;
        }

        var now = Time.GetTicksUsec() / 1e6;
        var dt = now - _warmupLast;
        _warmupLast = now;
        _warmupWorst = Math.Max(_warmupWorst, dt);
        if (!pace.Settled)
        {
            var queued = CompilesQueued();
            pace.Wait(queued, WorkersFree(queued), dt);
            if (pace.Settled)
            {
                GD.Print($"[warmup] {queued} shader compiles in {now - _warmupAt:0.00}s{(pace.TimedOut ? ", and not done: carrying on" : "")}");
            }

            return;
        }

        if (_stage.PiecesLeft > 0)
        {
            if (pace.Reveal(dt, WorkersFree(CompilesQueued())))
            {
                _stage.Reveal(pace.Step);
            }

            return;
        }

        if (!_hud.Visible)
        {
            _hud.Visible = true; // drawn once under the loading screen before that goes
            return;
        }

        EndWarmup();
    }

    /// <summary>
    /// Whether the engine's workers have finished every compile queued so far. Godot doesn't say, so this queues as many
    /// tasks behind them as may run at once, each waiting for the others: when they've all met, no compile is running.
    /// </summary>
    private bool WorkersFree(long queued)
    {
        if (_warmupProbes.Count > 0)
        {
            if (!_warmupProbes.TrueForAll(id => WorkerThreadPool.IsTaskCompleted(id)))
            {
                return false;
            }

            _warmupProbes.ForEach(id => WorkerThreadPool.WaitForTaskCompletion(id)); // frees them
            _warmupProbes.Clear();
        }
        else if (_warmupProbed != queued)
        {
            _warmupProbed = queued;
            var met = new CountdownEvent(BackgroundWorkers);
            for (var i = 0; i < BackgroundWorkers; i++)
            {
                _warmupProbes.Add(WorkerThreadPool.AddTask(Callable.From(() =>
                {
                    met.Signal();
                    met.Wait(TimeSpan.FromSeconds(5)); // should Godot ever run fewer at once, it costs this and no more
                }), highPriority: false, "Warm-up probe"));
            }

            return false;
        }

        return _warmupProbed == queued;
    }

    /// <summary>How many background tasks Godot runs at once: a share of its workers (one per CPU thread), as WorkerThreadPool::init has it.</summary>
    private static readonly int BackgroundWorkers = Math.Max(1, (int)(OS.GetProcessorCount()
        * ProjectSettings.GetSetting("threading/worker_pool/low_priority_thread_ratio", 0.3f).AsSingle()));

    private void EndWarmup()
    {
        _warmup = null;
        _stage.ShowAll();
        _hud.Visible = true;
        LoadingScreen.Current?.Leave();
        GD.Print($"[warmup] the stage is in after {Time.GetTicksUsec() / 1e6 - _warmupAt:0.00}s, longest frame {_warmupWorst * 1000:0} ms");
    }
}
