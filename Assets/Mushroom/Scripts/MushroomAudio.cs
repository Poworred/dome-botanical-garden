using System;
using UnityEngine;

namespace Mushroom
{
    /// <summary>整首原曲的时间轴（tools/stem_timelines.py → export_unity_audio.py 生成，时间为原曲秒数）。</summary>
    [Serializable]
    public class MasterData
    {
        public int fps;
        public float duration;
        public float bpm;
        public float[] acts;
        public float[] beats;
        public float[] bars;
        public float[] energy;
        public float[] low;
        public float[] mid;
        public float[] high;
        public float[] onset;
    }

    /// <summary>单条分轨：音频特征（每秒 fps 帧）+ MIDI 音符 + 鼓件击打时间。</summary>
    [Serializable]
    public class StemData
    {
        public string name;
        public int fps;
        public float duration;
        public float[] level;
        public float[] energy;
        public float[] onset;
        public float[] bright;
        public float[] noteT;
        public float[] noteD;
        public int[] noteP;
        public int[] noteV;
        public float[] kick;
        public float[] snare;
        public float[] clap;
        public float[] hat;
        public float[] tom;
    }

    /// <summary>按时间查询事件的游标：顺序播放时 O(1)，往回跳（循环、快退）时自动重置。</summary>
    public class EventCursor
    {
        readonly float[] _t;
        int _i = -1;

        public EventCursor(float[] times) { _t = times ?? Array.Empty<float>(); }

        /// <summary>推进到 t，返回最近一个 &lt;= t 的事件下标（没有则 -1），并给出这一帧新触发的事件数。</summary>
        public int Advance(float t, out int fired)
        {
            fired = 0;
            if (_i >= 0 && _i < _t.Length && _t[_i] > t) _i = -1;
            while (_i + 1 < _t.Length && _t[_i + 1] <= t) { _i++; fired++; }
            return _i;
        }

        public float Since(float t) => _i >= 0 ? t - _t[_i] : 999f;
        public float Envelope(float t, float decay) => _i >= 0 ? Mathf.Exp(-(t - _t[_i]) / decay) : 0f;
    }

    /// <summary>
    /// 播放整首原曲（九条分轨合成，202.8 s，循环），每帧把各轨的驱动值写进着色器全局变量，供所有材质读取。
    /// “每个动画绑一条音轨”：每个全局变量只来自一条分轨。
    /// 时间：AudioSource.time 按音频缓冲跳变，这里用帧时间平滑跟随，偏差超过 0.1 s 直接对齐。
    /// 支持跳转（Seek）和暂停，供手柄换段、快进快退。
    /// </summary>
    public class MushroomAudio : MonoBehaviour
    {
        public static MushroomAudio I { get; private set; }

        public AudioSource Source { get; private set; }
        public MasterData Master { get; private set; }
        public StemData Bass, Drums, Keyboard, Synth, Guitar, Brass, Strings, Fx, Percussion;

        // 本帧的驱动值（0–1 左右）
        public float T { get; private set; }
        public float Kick { get; private set; }      // 鼓：底鼓包络
        public float Snare { get; private set; }     // 鼓：军鼓 + 拍手包络
        public float Hat { get; private set; }       // 鼓：踩镲包络
        public float BassLevel { get; private set; } // 贝斯响度
        public float BassNote { get; private set; }  // 贝斯音符包络
        public int BassPitch { get; private set; }   // 最近一个贝斯音高
        public float Keys { get; private set; }      // 键盘音符包络
        public float SynthLevel { get; private set; }
        public float FxLevel { get; private set; }
        public float StringsLevel { get; private set; }
        public float Energy { get; private set; }
        public float BeatPhase { get; private set; } // 拍内相位 0–1
        public float BarPhase { get; private set; }  // 小节内相位 0–1
        public int KickIndex { get; private set; } = -1; // 最近一次底鼓在 Drums.kick 里的下标
        public bool Paused { get; private set; }
        public float Length => Source != null && Source.clip != null ? Source.clip.length : 0f;

        EventCursor _kick, _snare, _clap, _hat, _bass, _keys, _beats, _bars;
        float _t;

        static readonly int IdKick = Shader.PropertyToID("_MKick");
        static readonly int IdSnare = Shader.PropertyToID("_MSnare");
        static readonly int IdHat = Shader.PropertyToID("_MHat");
        static readonly int IdBass = Shader.PropertyToID("_MBass");
        static readonly int IdBassNote = Shader.PropertyToID("_MBassNote");
        static readonly int IdKeys = Shader.PropertyToID("_MKeys");
        static readonly int IdEnergy = Shader.PropertyToID("_MEnergy");
        static readonly int IdBeat = Shader.PropertyToID("_MBeat");
        static readonly int IdBar = Shader.PropertyToID("_MBar");
        static readonly int IdTime = Shader.PropertyToID("_MTime");

        static T Load<T>(string name) where T : class
        {
            var ta = Resources.Load<TextAsset>("Audio/" + name);
            return ta == null ? null : JsonUtility.FromJson<T>(ta.text);
        }

        void Awake()
        {
            I = this;
            Master = Load<MasterData>("master");
            Bass = Load<StemData>("stem_bass");
            Drums = Load<StemData>("stem_drums");
            Keyboard = Load<StemData>("stem_keyboard");
            Synth = Load<StemData>("stem_synth");
            Guitar = Load<StemData>("stem_guitar");
            Brass = Load<StemData>("stem_brass");
            Strings = Load<StemData>("stem_strings");
            Fx = Load<StemData>("stem_fx");
            Percussion = Load<StemData>("stem_percussion");

            _kick = new EventCursor(Drums?.kick);
            _snare = new EventCursor(Drums?.snare);
            _clap = new EventCursor(Drums?.clap);
            _hat = new EventCursor(Drums?.hat);
            _bass = new EventCursor(Bass?.noteT);
            _keys = new EventCursor(Keyboard?.noteT);
            _beats = new EventCursor(Master?.beats);
            _bars = new EventCursor(Master?.bars);

            Source = gameObject.AddComponent<AudioSource>();
            Source.clip = Resources.Load<AudioClip>("Audio/mushroom_full");
            Source.loop = true;
            Source.playOnAwake = false;
            Source.spatialBlend = 0f;
            if (Source.clip == null) Debug.LogError("[Audio] missing Audio/mushroom_full");
            Debug.Log($"[Audio] master={Master != null} beats={Master?.beats?.Length} kicks={Drums?.kick?.Length} keys={Keyboard?.noteT?.Length} clip={Source.clip?.length:F2}");
        }

        // 放在 Start：等同一帧里花园网格生成完再开播
        void Start()
        {
            if (Source.clip == null) return;
            Source.Play();
            // 调试用：adb shell am start ... -e start 67 → 从原曲 67 秒开始（逐段截图验证）
            float start = StartExtra();
            if (start > 0f) Seek(start);
        }

        static float StartExtra()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = act.Call<AndroidJavaObject>("getIntent");
                string s = intent.Call<string>("getStringExtra", "start");
                if (!string.IsNullOrEmpty(s) && float.TryParse(s, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var v))
                {
                    Debug.Log($"[Audio] start extra {v:F1}s");
                    return v;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Audio] start extra: " + e.Message); }
#endif
            return 0f;
        }

        public void Seek(float t)
        {
            if (Source == null || Source.clip == null) return;
            t = Mathf.Clamp(t, 0f, Source.clip.length - 0.05f);
            Source.time = t;
            _t = t;
            if (!Paused && !Source.isPlaying) Source.Play();
        }

        public void SetPaused(bool p)
        {
            Paused = p;
            if (Source == null) return;
            if (p) Source.Pause(); else Source.UnPause();
        }

        static float Sample(float[] a, int fps, float t)
        {
            if (a == null || a.Length == 0) return 0f;
            float x = t * fps;
            if (x <= 0f) return a[0];
            int i = (int)x;
            if (i >= a.Length - 1) return a[a.Length - 1];
            float f = x - i;
            return a[i] * (1f - f) + a[i + 1] * f;
        }

        static float Phase(float[] marks, int i, float t)
        {
            if (marks == null || i < 0 || i + 1 >= marks.Length) return 0f;
            return Mathf.Clamp01((t - marks[i]) / Mathf.Max(0.01f, marks[i + 1] - marks[i]));
        }

        void Update()
        {
            bool hasClip = Source != null && Source.clip != null;
            float raw = hasClip ? Source.time : _t + Time.deltaTime;
            if (hasClip && Source.isPlaying)
            {
                _t += Time.unscaledDeltaTime;
                float err = raw - _t;
                if (Mathf.Abs(err) > 0.1f) _t = raw; else _t += err * 0.08f;
            }
            else _t = raw;
            float t = _t;
            T = t;

            KickIndex = _kick.Advance(t, out _);
            _snare.Advance(t, out _);
            _clap.Advance(t, out _);
            _hat.Advance(t, out _);
            int bi = _bass.Advance(t, out _);
            _keys.Advance(t, out _);
            int beat = _beats.Advance(t, out _);
            int bar = _bars.Advance(t, out _);

            Kick = _kick.Envelope(t, 0.16f);
            Snare = Mathf.Max(_snare.Envelope(t, 0.12f), _clap.Envelope(t, 0.12f));
            Hat = _hat.Envelope(t, 0.06f);
            BassNote = _bass.Envelope(t, 0.22f);
            BassPitch = bi >= 0 && Bass != null ? Bass.noteP[bi] : 36;
            Keys = _keys.Envelope(t, 0.35f);
            BassLevel = Bass != null ? Sample(Bass.level, Bass.fps, t) : 0f;
            SynthLevel = Synth != null ? Sample(Synth.level, Synth.fps, t) : 0f;
            FxLevel = Fx != null ? Sample(Fx.level, Fx.fps, t) : 0f;
            StringsLevel = Strings != null ? Sample(Strings.level, Strings.fps, t) : 0f;
            Energy = Master != null ? Sample(Master.energy, Master.fps, t) : 0f;
            BeatPhase = Phase(Master?.beats, beat, t);
            BarPhase = Phase(Master?.bars, bar, t);

            Shader.SetGlobalFloat(IdKick, Kick);
            Shader.SetGlobalFloat(IdSnare, Snare);
            Shader.SetGlobalFloat(IdHat, Hat);
            Shader.SetGlobalFloat(IdBass, BassLevel);
            Shader.SetGlobalFloat(IdBassNote, BassNote);
            Shader.SetGlobalFloat(IdKeys, Keys);
            Shader.SetGlobalFloat(IdEnergy, Energy);
            Shader.SetGlobalFloat(IdBeat, BeatPhase);
            Shader.SetGlobalFloat(IdBar, BarPhase);
            Shader.SetGlobalFloat(IdTime, t);
        }
    }
}
