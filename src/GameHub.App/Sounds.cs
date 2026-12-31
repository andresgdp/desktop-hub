using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// The sounds of the interface. A thread of its own talks to Windows (XAudio2), so a sound never delays a movement.
/// With nothing to play the engine stops, and after a while it goes away. Without a sound card, nothing is heard and
/// nothing fails.
/// </summary>
public static class Sounds
{
    private readonly record struct Order(string? Name, float Volume, float Pitch, float Side);

    private static readonly BlockingCollection<Order> Orders = new(64);
    private static readonly CueGate Gate = new();
    private static readonly Random Chance = new();
    private static bool _on, _brushes, _started;
    private static double _level;

    public static void Follow(Hub hub)
    {
        void Read()
        {
            var s = hub.Settings;
            // Half of the way is how they were mixed. The ear does not hear in straight lines.
            (_on, _brushes, _level) = (s.Sounds && s.SoundLevel > 0, s.HoverSounds, Math.Pow(Math.Clamp(s.SoundLevel, 0, 100) / 50, 1.3));
        }
        hub.SettingsChanged += Read;
        Read();
    }

    /// <summary>Something is about to sound: the pointer reached a bar.</summary>
    public static void Ready() { if (_on) Send(default); }

    /// <param name="pitch">1 as it was made. Each time it also varies a little, as nothing sounds twice the same.</param>
    public static void Play(Cue cue, double volume = 1, double pitch = 1)
    {
        if (!_on || cue == Cue.Brush && !_brushes || !Gate.Allows(cue, Environment.TickCount64)) return;
        var name = cue switch { Cue.Tick => "tick" + Chance.Next(1, 5), Cue.Brush => "brush" + Chance.Next(1, 4), _ => cue.ToString().ToLowerInvariant() };
        // The small ones repeat the most. The ones with notes stay in tune.
        var loose = cue is Cue.Tick or Cue.Brush ? 0.03 : 0.006;
        // It comes a little from where the hand is.
        var at = Native.Cursor();
        var screen = Displays.At(at).Bounds;
        var side = (at.X - screen.X) / screen.Width - 0.5;
        Send(new Order(name, (float)(_level * volume * (0.92 + 0.08 * Chance.NextDouble())), (float)(pitch * (1 + loose * (2 * Chance.NextDouble() - 1))), (float)Math.Clamp(side, -0.5, 0.5)));
    }

    private static void Send(Order order)
    {
        if (!_started)
        {
            _started = true;
            new Thread(Work) { IsBackground = true, Name = "Sounds", Priority = ThreadPriority.AboveNormal }.Start();
        }
        Orders.TryAdd(order);
    }

    private static void Work()
    {
        Engine? engine = null;
        long failed = -60_000;
        while (true)
        {
            // It rests once the longest sound has ended, and leaves a minute later.
            var wait = engine is null ? Timeout.Infinite : engine.Running ? 3000 : 60_000;
            try
            {
                if (!Orders.TryTake(out var order, wait))
                {
                    if (engine!.Running) engine.Rest();
                    else { engine.Dispose(); engine = null; }
                    continue;
                }
                var now = Environment.TickCount64;
                if (engine is null && now - failed < 5000) continue;
                engine ??= new Engine();
                engine.Wake();
                if (order.Name is not null) engine.Play(order.Name, order.Volume, order.Pitch, order.Side);
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or IOException)
            {
                engine?.Dispose();
                engine = null;
                failed = Environment.TickCount64;
            }
        }
    }

    /// <summary>The part of XAudio2 this needs, called by its place in the tables of xaudio2.h.</summary>
    private sealed unsafe class Engine : IDisposable
    {
        private const int Voices = 16, Rate = 48000, SoundEffects = 5;
        private const uint EndOfStream = 0x40, WithoutPosition = 0x100;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Format { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Block, Bits, Extra; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Piece { public uint Flags, Bytes; public void* Data; public uint From, Length, LoopFrom, LoopLength, Loops; public void* Context; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct State { public void* Context; public uint Queued; public ulong Played; }

        [DllImport("xaudio2_9.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int XAudio2Create(out nint engine, uint flags, uint processor);

        private readonly nint _engine, _master;
        private readonly nint[] _voices = new nint[Voices];
        private readonly Dictionary<string, byte[]> _sounds = [];

        public bool Running { get; private set; }

        private static void* At(nint thing, int place) => (*(void***)thing)[place];

        private static void Check(int result) { if (result < 0) throw new COMException(null, result); }

        public Engine()
        {
            Check(XAudio2Create(out _engine, 0, 1));
            try
            {
                nint made;
                Check(((delegate* unmanaged[Stdcall]<nint, nint*, uint, uint, uint, char*, void*, int, int>)At(_engine, 7))(_engine, &made, 2, Rate, 0, null, null, SoundEffects));
                _master = made;
                var format = new Format { Tag = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * 4, Block = 4, Bits = 16 };
                for (var i = 0; i < Voices; i++)
                {
                    Check(((delegate* unmanaged[Stdcall]<nint, nint*, Format*, uint, float, void*, void*, void*, int>)At(_engine, 5))(_engine, &made, &format, 0, 2f, null, null, null));
                    _voices[i] = made;
                    Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)At(made, 19))(made, 0, 0));
                }
            }
            catch { Dispose(); throw; }
            Running = true;
        }

        public void Wake()
        {
            if (Running) return;
            Check(((delegate* unmanaged[Stdcall]<nint, int>)At(_engine, 8))(_engine));
            Running = true;
        }

        public void Rest()
        {
            ((delegate* unmanaged[Stdcall]<nint, void>)At(_engine, 9))(_engine);
            Running = false;
        }

        public void Play(string name, float volume, float pitch, float side)
        {
            if (!_sounds.TryGetValue(name, out var sound)) _sounds[name] = sound = Load(name);
            foreach (var voice in _voices)
            {
                State state;
                ((delegate* unmanaged[Stdcall]<nint, State*, uint, void>)At(voice, 25))(voice, &state, WithoutPosition);
                if (state.Queued > 0) continue;
                var ears = stackalloc float[] { 1 - Math.Max(0, side) * 0.6f, 1 + Math.Min(0, side) * 0.6f };
                Check(((delegate* unmanaged[Stdcall]<nint, uint, float*, uint, int>)At(voice, 14))(voice, 2, ears, 0));
                Check(((delegate* unmanaged[Stdcall]<nint, float, uint, int>)At(voice, 12))(voice, volume, 0));
                Check(((delegate* unmanaged[Stdcall]<nint, float, uint, int>)At(voice, 26))(voice, pitch, 0));
                // The array is pinned: it does not move while it sounds.
                var piece = new Piece { Flags = EndOfStream, Bytes = (uint)sound.Length, Data = (void*)Marshal.UnsafeAddrOfPinnedArrayElement(sound, 0) };
                Check(((delegate* unmanaged[Stdcall]<nint, Piece*, void*, int>)At(voice, 21))(voice, &piece, null));
                return;
            }
        }

        /// <summary>The samples of a file made by tools/make-sounds.py: stereo, 16 bits, after a header of 44 bytes.</summary>
        private static byte[] Load(string name)
        {
            using var file = Application.GetResourceStream(new Uri($"pack://application:,,,/Sounds/{name}.wav")).Stream;
            file.Position = 44;
            var samples = GC.AllocateUninitializedArray<byte>((int)file.Length - 44, pinned: true);
            file.ReadExactly(samples);
            return samples;
        }

        public void Dispose()
        {
            foreach (var voice in _voices.Append(_master))
                if (voice != 0) ((delegate* unmanaged[Stdcall]<nint, void>)At(voice, 18))(voice);
            Marshal.Release(_engine);
        }
    }
}
