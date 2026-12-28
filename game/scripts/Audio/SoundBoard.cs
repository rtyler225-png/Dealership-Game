using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Events;
using Godot;

namespace DealershipTycoon.Game.Audio;

/// <summary>
/// Placeholder audio, synthesized at startup so the repo needs no sound files: a cash register on each
/// sale, chimes for good news, a buzz for bad news, and quiet road traffic in the background.
/// </summary>
public partial class SoundBoard : Node, ISessionView
{
    private const int Rate = 22050;
    private readonly Dictionary<string, AudioStreamWav> _sounds = [];
    private readonly List<AudioStreamPlayer> _players = [];
    private int _next;
    private AudioStreamPlayer? _traffic;

    public void Bind(GameSession session)
    {
        _sounds["sale"] = Build(CashRegister());
        _sounds["good"] = Build(Chime(880, 1320));
        _sounds["doorbell"] = Build(Chime(660, 880));
        _sounds["bad"] = Build(Buzz());

        for (int i = 0; i < 4; i++)
        {
            var player = new AudioStreamPlayer { VolumeDb = -8 };
            AddChild(player);
            _players.Add(player);
        }

        _traffic = new AudioStreamPlayer { Stream = Build(Traffic(), loop: true), VolumeDb = -24, Autoplay = true };
        AddChild(_traffic);

        session.SimEventRaised += e =>
        {
            switch (e)
            {
                case CarSold:
                    Play("sale");
                    break;
                case PrivateSellerArrived:
                    Play("doorbell");
                    break;
                case AuctionWon or StaffHired or ReconFinished or PrivateSellerBought or DealershipTycoon.Sim.Systems.SystemUnlocked or DealershipTycoon.Sim.Systems.GoalCompleted or CarReturnedByArbitration:
                    Play("good");
                    break;
                case CarStolen or StaffLeft { Quit: true } or WentBankrupt or CashNegative:
                    Play("bad");
                    break;
            }
        };
    }

    public override void _ExitTree()
    {
        // Release the generated streams so Godot doesn't report them as leaked at exit.
        if (_traffic is not null)
        {
            _traffic.Stop();
            _traffic.Stream = null;
            _traffic.Free();
            _traffic = null;
        }

        foreach (var player in _players)
        {
            player.Stop();
            player.Stream = null;
        }

        foreach (var sound in _sounds.Values)
        {
            sound.Dispose();
        }

        _sounds.Clear();
    }

    public void Play(string name)
    {
        if (!_sounds.TryGetValue(name, out var sound))
        {
            return;
        }

        var player = _players[_next];
        _next = (_next + 1) % _players.Count;
        player.Stream = sound;
        player.Play();
    }

    private static AudioStreamWav Build(float[] samples, bool loop = false)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short s = (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            bytes[i * 2] = (byte)(s & 0xFF);
            bytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = bytes,
        };
        if (loop)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = samples.Length;
        }

        return wav;
    }

    /// <summary>"Ka-ching": a bell pair over a short mechanical clunk.</summary>
    private static float[] CashRegister()
    {
        int n = (int)(Rate * 0.9);
        var data = new float[n];
        var rng = new Random(1);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float clunk = t < 0.06f ? (float)(rng.NextDouble() * 2 - 1) * (1 - t / 0.06f) * 0.5f : 0;
            float bell = 0;
            if (t > 0.08f)
            {
                float tb = t - 0.08f;
                bell = (Mathf.Sin(2 * Mathf.Pi * 2093 * tb) * 0.5f + Mathf.Sin(2 * Mathf.Pi * 2637 * tb) * 0.35f) * Mathf.Exp(-tb * 5f);
            }

            data[i] = (clunk + bell) * 0.6f;
        }

        return data;
    }

    private static float[] Chime(float a, float b)
    {
        int n = (int)(Rate * 0.5);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float freq = t < 0.12f ? a : b;
            data[i] = Mathf.Sin(2 * Mathf.Pi * freq * t) * Mathf.Exp(-t * 6f) * 0.4f;
        }

        return data;
    }

    private static float[] Buzz()
    {
        int n = (int)(Rate * 0.45);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float square = Mathf.Sin(2 * Mathf.Pi * 150 * t) > 0 ? 1 : -1;
            data[i] = square * 0.18f * (1 - t / 0.45f);
        }

        return data;
    }

    /// <summary>Low rumbling brown noise with slow swells, like a road a little way off.</summary>
    private static float[] Traffic()
    {
        int n = Rate * 6;
        var data = new float[n];
        var rng = new Random(7);
        float brown = 0;
        for (int i = 0; i < n; i++)
        {
            brown = (brown + (float)(rng.NextDouble() * 2 - 1) * 0.02f) * 0.995f;
            float t = i / (float)Rate;
            float swell = 0.6f + 0.4f * Mathf.Sin(2 * Mathf.Pi * t / 6f);
            data[i] = brown * 4f * swell;
        }

        return data;
    }
}
