namespace DealershipTycoon.Game.Core;

/// <summary>
/// Rolling one-second numbers for the debug overlay: how many ticks ran and what they cost.
/// The prototype target is 60 fps at 4x with 50+ people and 60 cars, so this is watched from day one.
/// </summary>
public sealed class SimPerf
{
    private double _windowSeconds;
    private int _windowTicks;
    private int _windowFrames;
    private double _windowSimMs;
    private double _windowMaxFrameSimMs;

    public int TicksPerSecond { get; private set; }

    public double FramesPerSecond { get; private set; }

    /// <summary>Average sim time per tick, in milliseconds.</summary>
    public double MsPerTick { get; private set; }

    /// <summary>Worst sim time spent in one frame in the last second, in milliseconds.</summary>
    public double MaxFrameSimMs { get; private set; }

    public int DroppedFrames { get; private set; }

    private int _windowDropped;

    public void Record(int ticks, double simMs, double frameSeconds, bool fellBehind)
    {
        _windowSeconds += frameSeconds;
        _windowTicks += ticks;
        _windowFrames++;
        _windowSimMs += simMs;
        _windowMaxFrameSimMs = Math.Max(_windowMaxFrameSimMs, simMs);
        if (fellBehind)
        {
            _windowDropped++;
        }

        if (_windowSeconds < 1.0)
        {
            return;
        }

        TicksPerSecond = (int)Math.Round(_windowTicks / _windowSeconds);
        FramesPerSecond = _windowFrames / _windowSeconds;
        MsPerTick = _windowTicks > 0 ? _windowSimMs / _windowTicks : 0;
        MaxFrameSimMs = _windowMaxFrameSimMs;
        DroppedFrames = _windowDropped;

        _windowSeconds = 0;
        _windowTicks = 0;
        _windowFrames = 0;
        _windowSimMs = 0;
        _windowMaxFrameSimMs = 0;
        _windowDropped = 0;
    }
}
