using System.Collections;
using System.Collections.Generic;
using HyraxDefender.Core;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Plays every sound (same design as godot/scripts/core/AudioNode.cs): music cross-faded
    /// between menu and level, the ambience loop, and pooled voices for the core's sound
    /// events, with 3D voices for animals. Volumes come from the shared GameSettings.
    /// Clips live in Assets/Resources/Audio.
    /// </summary>
    public class AudioDriver : MonoBehaviour
    {
        public static AudioDriver Instance { get; private set; }

        const int FlatVoices = 12, WorldVoices = 16;

        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> _flat = new List<AudioSource>();
        readonly List<AudioSource> _world = new List<AudioSource>();
        readonly Dictionary<AudioSource, float> _baseVolume = new Dictionary<AudioSource, float>();
        AudioSource _musicA, _musicB, _ambience, _currentMusic;
        string _currentMusicName;
        int _flatNext, _worldNext;
        float _musicPitch = 1f, _musicPitchTarget = 1f;
        float _musicFade = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (Instance != null)
                return;
            var go = new GameObject("Audio");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<AudioDriver>();
        }

        void Awake()
        {
            for (int i = 0; i < FlatVoices; i++)
                _flat.Add(NewSource($"Sfx{i}", false));
            for (int i = 0; i < WorldVoices; i++)
                _world.Add(NewSource($"World{i}", true));
            _musicA = NewSource("MusicA", false);
            _musicB = NewSource("MusicB", false);
            _ambience = NewSource("Ambience", false);
            _musicA.loop = _musicB.loop = _ambience.loop = true;
            GameSettings.Load();
        }

        AudioSource NewSource(string name, bool world)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
            if (world)
            {
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 9f;
                source.maxDistance = 90f;
                source.dopplerLevel = 0f;
                source.spread = 40f;
            }
            return source;
        }

        AudioClip Clip(string name)
        {
            if (_clips.TryGetValue(name, out var clip))
                return clip;
            clip = Resources.Load<AudioClip>("Audio/" + name);
            if (clip == null)
                Debug.LogWarning($"Missing sound Audio/{name}");
            _clips[name] = clip;
            return clip;
        }

        static float Sfx => GameSettings.EffectiveSfx;
        static float Music => GameSettings.EffectiveMusic * 0.8f;

        public void Play(string name, float volume = 1f, float pitch = 1f)
        {
            var clip = Clip(name);
            if (clip == null)
                return;
            var source = _flat[_flatNext];
            _flatNext = (_flatNext + 1) % _flat.Count;
            source.clip = clip;
            source.volume = volume * Sfx;
            source.pitch = pitch;
            source.Play();
        }

        public void PlayAt(string name, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            var clip = Clip(name);
            if (clip == null)
                return;
            var source = _world[_worldNext];
            _worldNext = (_worldNext + 1) % _world.Count;
            source.transform.position = position;
            source.clip = clip;
            source.volume = Mathf.Min(1f, volume * 1.5f) * Sfx;
            source.pitch = pitch;
            source.Play();
        }

        public void Play(SoundEvent sound)
        {
            if (sound.Positional)
                PlayAt(sound.Name, sound.Point.ToUnity(), sound.Volume, sound.Pitch);
            else
                Play(sound.Name, sound.Volume, sound.Pitch);
        }

        public void PlayMusic(string name, bool withAmbience)
        {
            if (withAmbience && !_ambience.isPlaying)
            {
                _ambience.clip = Clip(SoundBank.Ambience);
                _ambience.Play();
            }
            else if (!withAmbience)
            {
                _ambience.Stop();
            }
            _musicPitchTarget = 1f;
            if (_currentMusicName == name && _currentMusic != null && _currentMusic.isPlaying)
                return;
            _currentMusicName = name;
            var previous = _currentMusic;
            _currentMusic = previous == _musicA ? _musicB : _musicA;
            _currentMusic.clip = Clip(name);
            _currentMusic.volume = 0f;
            _currentMusic.Play();
            StopAllCoroutines();
            StartCoroutine(CrossFade(_currentMusic, previous));
        }

        IEnumerator CrossFade(AudioSource incoming, AudioSource outgoing)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.8f)
            {
                _musicFade = t;
                incoming.volume = Music * t;
                if (outgoing != null)
                    outgoing.volume = Music * (1f - t);
                yield return null;
            }
            _musicFade = 1f;
            if (outgoing != null && outgoing != incoming)
                outgoing.Stop();
        }

        public void SetMusicPitch(float pitch) => _musicPitchTarget = pitch;

        void Update()
        {
            GameSettings.Refresh(); // pick up volume changes made in the other engine
            _musicPitch = Mathf.MoveTowards(_musicPitch, _musicPitchTarget, Time.unscaledDeltaTime * 0.3f);
            if (_currentMusic != null)
            {
                _currentMusic.pitch = _musicPitch;
                if (_musicFade >= 1f)
                    _currentMusic.volume = Music;
            }
            _ambience.volume = 0.32f * Sfx;
        }

        /// <summary>Gives every button under an object hover and click sounds.</summary>
        public static void AddButtonSounds(GameObject root)
        {
            foreach (var button in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                if (button.GetComponent<ButtonSounds>() != null)
                    continue;
                button.gameObject.AddComponent<ButtonSounds>();
                button.onClick.AddListener(() => Instance?.Play(SoundBank.UiClick, 0.8f));
            }
        }
    }

    /// <summary>Hover sound for a button.</summary>
    public class ButtonSounds : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler
    {
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData) =>
            AudioDriver.Instance?.Play(SoundBank.UiHover, 0.6f);
    }
}
