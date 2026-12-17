using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>
    /// Autoload that plays every sound: music (cross-faded between menu and level),
    /// the ambience loop, and pooled players for the core's sound events, with 3D
    /// players for animals so calls come from where the animal is.
    /// Volumes come from the shared GameSettings.
    /// </summary>
    public partial class AudioNode : Node
    {
        public static AudioNode Instance { get; private set; }

        const string Folder = "res://assets/audio/game/";
        const int FlatVoices = 12, WorldVoices = 16;

        readonly Dictionary<string, AudioStream> _streams = new Dictionary<string, AudioStream>();
        readonly List<AudioStreamPlayer> _flat = new List<AudioStreamPlayer>();
        readonly List<AudioStreamPlayer3D> _world = new List<AudioStreamPlayer3D>();
        AudioStreamPlayer _musicA, _musicB, _ambience;
        AudioStreamPlayer _currentMusic;
        string _currentMusicName;
        int _flatNext, _worldNext;
        int _musicBus, _sfxBus;
        float _musicPitch = 1f, _musicPitchTarget = 1f;

        public override void _Ready()
        {
            Instance = this;
            ProcessMode = ProcessModeEnum.Always; // pause menu sounds still play
            _musicBus = AddBus("Music");
            _sfxBus = AddBus("Sfx");

            foreach (string name in SoundBank.All())
                Load(name);
            foreach (string name in new[] { SoundBank.MenuMusic, SoundBank.LevelMusic, SoundBank.Ambience })
                MakeLoop(Load(name));

            for (int i = 0; i < FlatVoices; i++)
            {
                var player = new AudioStreamPlayer { Bus = "Sfx" };
                AddChild(player);
                _flat.Add(player);
            }
            for (int i = 0; i < WorldVoices; i++)
            {
                var player = new AudioStreamPlayer3D
                {
                    Bus = "Sfx",
                    UnitSize = 9f,
                    MaxDistance = 90f,
                    AttenuationFilterCutoffHz = 9000f,
                    AttenuationFilterDb = -6f,
                    PanningStrength = 0.8f,
                };
                AddChild(player);
                _world.Add(player);
            }
            _musicA = new AudioStreamPlayer { Bus = "Music" };
            _musicB = new AudioStreamPlayer { Bus = "Music" };
            _ambience = new AudioStreamPlayer { Bus = "Sfx", VolumeDb = -10f };
            AddChild(_musicA);
            AddChild(_musicB);
            AddChild(_ambience);

            GameSettings.Load();
            GameSettings.Changed += ApplyVolumes;
            ApplyVolumes();
        }

        public override void _ExitTree() => GameSettings.Changed -= ApplyVolumes;

        static int AddBus(string name)
        {
            int index = AudioServer.GetBusIndex(name);
            if (index >= 0)
                return index;
            AudioServer.AddBus();
            index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, "Master");
            return index;
        }

        AudioStream Load(string name)
        {
            if (_streams.TryGetValue(name, out var stream))
                return stream;
            string path = Folder + name + ".wav";
            stream = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
            if (stream == null)
                GD.PushWarning($"Missing sound {path}");
            _streams[name] = stream;
            return stream;
        }

        static void MakeLoop(AudioStream stream)
        {
            if (stream is AudioStreamWav wav)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopBegin = 0;
                wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate);
            }
        }

        void ApplyVolumes()
        {
            AudioServer.SetBusVolumeDb(_musicBus, GameSettings.ToDecibels(GameSettings.EffectiveMusic * 0.8f));
            AudioServer.SetBusVolumeDb(_sfxBus, GameSettings.ToDecibels(GameSettings.EffectiveSfx));
        }

        /// <summary>Plays a 2D sound (UI, hits, set pieces).</summary>
        public void Play(string name, float volume = 1f, float pitch = 1f)
        {
            var stream = Load(name);
            if (stream == null)
                return;
            var player = _flat[_flatNext];
            _flatNext = (_flatNext + 1) % _flat.Count;
            player.Stream = stream;
            player.VolumeDb = Mathf.LinearToDb(Mathf.Max(volume, 0.0001f));
            player.PitchScale = pitch;
            player.Play();
        }

        /// <summary>Plays a sound at a point in the world (animal calls, crashes).</summary>
        public void PlayAt(string name, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            var stream = Load(name);
            if (stream == null)
                return;
            var player = _world[_worldNext];
            _worldNext = (_worldNext + 1) % _world.Count;
            player.Stream = stream;
            player.GlobalPosition = position;
            player.VolumeDb = Mathf.LinearToDb(Mathf.Max(volume, 0.0001f)) + 4f;
            player.PitchScale = pitch;
            player.Play();
        }

        public void Play(SoundEvent sound)
        {
            if (sound.Positional)
                PlayAt(sound.Name, sound.Point.ToGodot(), sound.Volume, sound.Pitch);
            else
                Play(sound.Name, sound.Volume, sound.Pitch);
        }

        /// <summary>Cross-fades to a music loop (no-op if it is already playing).</summary>
        public void PlayMusic(string name, bool withAmbience)
        {
            if (withAmbience && !_ambience.Playing)
            {
                _ambience.Stream = Load(SoundBank.Ambience);
                _ambience.Play();
            }
            else if (!withAmbience)
            {
                _ambience.Stop();
            }
            _musicPitchTarget = 1f;
            if (_currentMusicName == name && _currentMusic != null && _currentMusic.Playing)
                return;
            _currentMusicName = name;
            var previous = _currentMusic;
            _currentMusic = previous == _musicA ? _musicB : _musicA;
            _currentMusic.Stream = Load(name);
            _currentMusic.VolumeDb = -40f;
            _currentMusic.Play();
            var tween = CreateTween().SetParallel();
            tween.TweenProperty(_currentMusic, "volume_db", 0f, 0.8f);
            if (previous != null && previous.Playing)
            {
                tween.TweenProperty(previous, "volume_db", -40f, 0.8f);
                tween.Chain().TweenCallback(Callable.From(previous.Stop));
            }
        }

        /// <summary>Music speed (the final stretch plays it a little faster and higher).</summary>
        public void SetMusicPitch(float pitch) => _musicPitchTarget = pitch;

        public override void _Process(double delta)
        {
            _musicPitch = Mathf.MoveToward(_musicPitch, _musicPitchTarget, (float)delta * 0.3f);
            if (_currentMusic != null)
                _currentMusic.PitchScale = _musicPitch;
        }

        /// <summary>Gives every button under a node hover and click sounds.</summary>
        public static void AddButtonSounds(Node root)
        {
            foreach (Node child in root.FindChildren("*", "BaseButton", true, false))
            {
                if (child is BaseButton button && !button.HasMeta("sounds"))
                {
                    button.SetMeta("sounds", true);
                    button.MouseEntered += () => Instance?.Play(SoundBank.UiHover, 0.6f);
                    button.Pressed += () => Instance?.Play(SoundBank.UiClick, 0.8f);
                }
            }
        }
    }
}
