using System.Collections.Generic;
using UnityEngine;

/// <summary>Plays every sound in the arena. The clips come from Tools/make_sounds.py (see Assets/Resources/Audio/CREDITS.txt). A blow is heard from where it lands.</summary>
public class GameAudio : MonoBehaviour
{
    const int Voices = 22;

    private static GameAudio instance;
    private static readonly Dictionary<string, AudioClip[]> clips = new Dictionary<string, AudioClip[]>();
    private static readonly Dictionary<string, int> lastPick = new Dictionary<string, int>();
    private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
    private readonly AudioSource[] pool = new AudioSource[Voices];
    private readonly float[] startedAt = new float[Voices];
    private AudioSource flat, voice;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; clips.Clear(); lastPick.Clear(); AudioListener.pause = false; }

    public static GameAudio Ensure()
    {
        if (instance == null) instance = new GameObject("GameAudio").AddComponent<GameAudio>();
        ApplyVolume();
        return instance;
    }

    public static void ApplyVolume()
    {
        float v = MatchSettings.Volume / 10f;
        AudioListener.volume = v * v; // so that each step sounds equally large
    }

    public static AudioClip Clip(string name)
    {
        AudioClip[] c = Set(name);
        if (c.Length == 0) return null;
        // Never the same recording twice in a row.
        int before, pick = Random.Range(0, c.Length);
        if (c.Length > 1 && lastPick.TryGetValue(name, out before) && pick == before) pick = (pick + 1 + Random.Range(0, c.Length - 1)) % c.Length;
        lastPick[name] = pick;
        return c[pick];
    }

    /// <summary>One sound, or its numbered variations (hit1, hit2 ...).</summary>
    static AudioClip[] Set(string name)
    {
        AudioClip[] c;
        if (clips.TryGetValue(name, out c)) return c;
        List<AudioClip> l = new List<AudioClip>();
        AudioClip one = Resources.Load<AudioClip>("Audio/" + name);
        if (one != null) l.Add(one);
        for (int i = 1; i < 13; i++)
        {
            one = Resources.Load<AudioClip>("Audio/" + name + i);
            if (one == null) break;
            l.Add(one);
        }
        return clips[name] = l.ToArray();
    }

    void Awake()
    {
        AudioListener.pause = false;
        for (int i = 0; i < Voices; i++) { pool[i] = Source(gameObject.transform, "Voice", null, false); startedAt[i] = -99f; }
        flat = Source(transform, "Flat", null, false);
        flat.spatialBlend = 0f;
        flat.ignoreListenerPause = true; // menus
        voice = Source(transform, "Announcer", null, false);
        voice.spatialBlend = 0f;
        voice.priority = 0;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    /// <summary>A sound source that belongs to something in the arena.</summary>
    public static AudioSource Source(Transform parent, string objectName, string clip, bool loop)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        AudioSource a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.loop = loop;
        if (clip != null) a.clip = Clip(clip);
        a.spatialBlend = 0.8f;
        a.rolloffMode = AudioRolloffMode.Logarithmic;
        a.minDistance = 4.5f;
        a.maxDistance = 60f;
        a.dopplerLevel = 0f;
        a.spread = 40f;
        return a;
    }

    public static void Play(string name, Vector3 pos, float volume = 1f, float pitch = 1f)
    {
        if (!Application.isPlaying || volume < 0.02f) return;
        GameAudio g = instance != null ? instance : Ensure();
        float now = Time.unscaledTime, before;
        if (g.lastPlayed.TryGetValue(name, out before) && now - before < 0.045f) return; // the same sound twice at once is only louder
        AudioClip c = Clip(name);
        if (c == null) return;
        g.lastPlayed[name] = now;
        int pick = 0;
        for (int i = 0; i < Voices; i++)
        {
            if (!g.pool[i].isPlaying) { pick = i; break; }
            if (g.startedAt[i] < g.startedAt[pick]) pick = i;
        }
        AudioSource a = g.pool[pick];
        g.startedAt[pick] = now;
        a.transform.position = pos;
        a.clip = c;
        a.volume = Mathf.Clamp01(volume);
        a.pitch = pitch * Random.Range(0.93f, 1.07f);
        a.Play();
    }

    /// <summary>Menus, countdown and horn: no place in the arena.</summary>
    public static void Flat(string name, float volume = 1f, float pitch = 1f)
    {
        if (!Application.isPlaying) return;
        GameAudio g = instance != null ? instance : Ensure();
        AudioClip c = Clip(name);
        if (c == null) return;
        g.flat.pitch = pitch;
        g.flat.PlayOneShot(c, volume);
    }

    /// <summary>The arena announcer. A recording of your own takes the place of the built-in one: put a file with the same name
    /// (three, two, one, activate, cease) into Assets/Resources/Audio/MyVoice.</summary>
    public static void Say(string word)
    {
        if (!Application.isPlaying) return;
        GameAudio g = instance != null ? instance : Ensure();
        AudioClip c = Resources.Load<AudioClip>("Audio/MyVoice/" + word);
        if (c == null) c = Resources.Load<AudioClip>("Audio/Voice/" + word);
        if (c == null) return;
        g.voice.clip = c;
        g.voice.volume = 1f;
        g.voice.Play();
    }

    /// <summary>The sound of one blow.</summary>
    public static void Blow(Vector3 at, float amount, HitKind kind)
    {
        if (kind == HitKind.Fire) return;
        float loud = Mathf.Clamp01(0.3f + amount / 11f);
        if (kind == HitKind.Cut) Play("cut", at, loud, Mathf.Lerp(1.2f, 0.85f, amount / 10f));
        else if (kind == HitKind.Stab) Play("crunch", at, loud);
        else Play("hit", at, loud * 0.9f);
        if (amount > 6f) Play("smash", at, Mathf.Clamp01(amount / 14f), Mathf.Lerp(1.12f, 0.88f, amount / 25f));
        // Bits that fly off patter down a moment later.
        if (amount > 3f && Random.value < 0.6f) Play("rattle", at, Mathf.Clamp01(amount / 25f + 0.15f));
    }
}
