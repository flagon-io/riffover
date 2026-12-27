using System;
using System.Linq;
using Godot;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// What the game opens on: it puts the loading screen up, lets it reach the monitor, and only then starts
/// <see cref="Main"/>, which builds the stage. The first start on a PC has all the stage's shaders to compile, and
/// anything slow in there should happen behind a loading screen, never in a window that hasn't drawn yet
/// (Main.Warmup.cs has the rest). Screenshots and headless runs go straight to the game.
/// </summary>
public partial class Boot : Node
{
    /// <summary>Frames of loading screen before the game starts building: enough for one to be on the monitor.</summary>
    private const int FramesFirst = 3;

    private int _frames;

    /// <summary>Whether this run draws a loading screen: not without a window, nor for a screenshot.</summary>
    private static bool Shown => DisplayServer.GetName() != "headless"
        && !OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--shot=", StringComparison.Ordinal));

    public override void _Ready()
    {
        if (Shown)
        {
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LoadingScreen { Name = "Loading" });
        }
        else
        {
            _frames = FramesFirst;
        }
    }

    public override void _Process(double delta)
    {
        if (_frames++ < FramesFirst)
        {
            return;
        }

        SetProcess(false);
        var tree = GetTree();
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate();
        tree.Root.AddChild(main);
        tree.CurrentScene = main;
        QueueFree();
    }
}
