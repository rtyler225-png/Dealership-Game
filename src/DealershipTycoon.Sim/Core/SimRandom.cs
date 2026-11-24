using System.Numerics;

namespace DealershipTycoon.Sim.Core;

/// <summary>
/// Deterministic random numbers for the simulation (xoshiro256**). The full state is saved with the
/// game, so a loaded save continues with exactly the same sequence. Never use System.Random in the sim.
/// </summary>
public sealed class SimRandom
{
    private ulong _s0, _s1, _s2, _s3;

    public SimRandom(ulong seed)
    {
        ulong x = seed;
        _s0 = SplitMix64(ref x);
        _s1 = SplitMix64(ref x);
        _s2 = SplitMix64(ref x);
        _s3 = SplitMix64(ref x);
    }

    private SimRandom(ulong s0, ulong s1, ulong s2, ulong s3)
    {
        _s0 = s0;
        _s1 = s1;
        _s2 = s2;
        _s3 = s3;
    }

    public static SimRandom FromState(IReadOnlyList<ulong> state)
    {
        if (state.Count != 4)
        {
            throw new ArgumentException("Random state must have exactly 4 values.", nameof(state));
        }

        if (state.All(v => v == 0))
        {
            throw new ArgumentException("Random state cannot be all zeros.", nameof(state));
        }

        return new SimRandom(state[0], state[1], state[2], state[3]);
    }

    public ulong[] GetState() => [_s0, _s1, _s2, _s3];

    public ulong NextULong()
    {
        ulong result = BitOperations.RotateLeft(_s1 * 5, 7) * 9;
        ulong t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = BitOperations.RotateLeft(_s3, 45);
        return result;
    }

    /// <summary>A double in [0, 1).</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

    /// <summary>An int in [0, maxExclusive).</summary>
    public int NextInt(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);
        return (int)(((NextULong() >> 32) * (ulong)maxExclusive) >> 32);
    }

    /// <summary>An int in [minInclusive, maxExclusive).</summary>
    public int Range(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Range must not be empty.");
        }

        return minInclusive + NextInt(maxExclusive - minInclusive);
    }

    /// <summary>A double in [min, max).</summary>
    public double Range(double min, double max) => min + NextDouble() * (max - min);

    /// <summary>True with probability <paramref name="probability"/> (clamped to [0, 1]).</summary>
    public bool Chance(double probability) => NextDouble() < probability;

    private static ulong SplitMix64(ref ulong x)
    {
        ulong z = x += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
