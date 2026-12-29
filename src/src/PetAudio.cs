using Godot;

namespace TonyDuty;

internal enum PetSound { Spring, Elephant, MetalPipe, Ice }

/// <summary>Optional, owner-scoped SFX playback. Event timing belongs to the caller.</summary>
internal sealed class PetAudio : IDisposable
{
    private static readonly Dictionary<PetSound, AudioStreamWav> Streams = new();
    private static readonly HashSet<PetSound> FailedSounds = new();
    private static bool _warnedMissingBus;
    private readonly Node _owner;
    private AudioStreamPlayer? _player;
    private bool _warnedPlayback;
    private bool _disposed;

    internal int PlayCount { get; private set; }
    internal PetSound? LastSound { get; private set; }

    internal PetAudio(Node owner)
    {
        _owner = owner;
        PetAudioSettings.Changed += ApplyVolume;
    }

    private void ApplyVolume()
    {
        if (_disposed || !GodotObject.IsInstanceValid(_player) || _player!.IsQueuedForDeletion()) return;
        try
        {
            _player.VolumeLinear = PetAudioSettings.Volume * (LastSound == PetSound.MetalPipe ? 0.5f : 1f)
                * Math.Clamp(TonySettings.VolumePercent, 0, 100) / 100f;
        }
        catch (Exception error) { WarnPlaybackOnce(error); }
    }

    internal void Play(PetSound sound)
    {
        if (_disposed) return;
        try
        {
            if (!GodotObject.IsInstanceValid(_owner) || !_owner.IsInsideTree()
                || _owner.IsQueuedForDeletion()) return;
            // Never fall back to Master: the game's existing SFX bus applies
            // the user's master/effect volume exactly once.
            if (AudioServer.GetBusIndex("SFX") < 0)
            {
                if (GodotObject.IsInstanceValid(_player)) _player!.Stop();
                if (!_warnedMissingBus)
                {
                    _warnedMissingBus = true;
                    GD.PushWarning("[TonyDuty] SFX bus unavailable; pet sound skipped.");
                }
                return;
            }

            AudioStreamWav? stream = GetStream(sound);
            if (stream is null) return;
            AudioStreamPlayer player = GetPlayer();
            // Reuse one player and stop its previous stream before starting a new
            // one; repeated interactions cannot accumulate simultaneous sounds.
            player.Stop();
            player.Bus = "SFX";
            player.Stream = stream;
            LastSound = sound;
            ApplyVolume();
            player.Play();
            PlayCount++;
        }
        catch (Exception error)
        {
            WarnPlaybackOnce(error);
        }
    }

    private static AudioStreamWav? GetStream(PetSound sound)
    {
        if (FailedSounds.Contains(sound)) return null;
        if (Streams.TryGetValue(sound, out var cached)) return cached;
        try
        {
            string resourceName = sound switch
            {
                PetSound.Spring => "TonyDuty.Sounds.Spring.wav",
                PetSound.Elephant => "TonyDuty.Sounds.Elephant.wav",
                PetSound.MetalPipe => "TonyDuty.Sounds.MetalPipe.wav",
                PetSound.Ice => "TonyDuty.Sounds.Ice.wav",
                _ => throw new ArgumentOutOfRangeException(nameof(sound), sound, "Unknown pet sound.")
            };
            using var resource = typeof(PetAudio).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException(resourceName);
            using var bytes = new MemoryStream();
            resource.CopyTo(bytes);
            var stream = AudioStreamWav.LoadFromBuffer(bytes.ToArray())
                ?? throw new InvalidDataException($"Cannot decode {resourceName}.");
            stream.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
            Streams.Add(sound, stream);
            return stream;
        }
        catch (Exception error)
        {
            FailedSounds.Add(sound);
            GD.PushWarning($"[TonyDuty] Sound {sound} unavailable; skipped: {error.Message}");
            return null;
        }
    }

    private AudioStreamPlayer GetPlayer()
    {
        if (GodotObject.IsInstanceValid(_player))
        {
            if (!_player!.IsQueuedForDeletion()) return _player;
            _player.Stop();
        }
        var player = new AudioStreamPlayer
        {
            Name = "TonyPetAudio", Bus = "SFX", VolumeLinear = 1f,
            PitchScale = 1f, MaxPolyphony = 1,
            ProcessMode = Node.ProcessModeEnum.Inherit
        };
        try
        {
            _owner.AddChild(player);
            _player = player;
            return player;
        }
        catch
        {
            player.Free();
            throw;
        }
    }

    private void WarnPlaybackOnce(Exception error)
    {
        if (_warnedPlayback) return;
        _warnedPlayback = true;
        GD.PushWarning($"[TonyDuty] Pet sound skipped; UI remains active: {error.Message}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        PetAudioSettings.Changed -= ApplyVolume;
        AudioStreamPlayer? player = _player;
        _player = null;
        if (!GodotObject.IsInstanceValid(player)) return;
        try
        {
            player!.Stop();
            player.Stream = null;
            if (player.IsQueuedForDeletion()) return;
            if (player.IsInsideTree()) player.QueueFree();
            else player.Free();
        }
        catch (Exception error)
        {
            WarnPlaybackOnce(error);
        }
    }
}
