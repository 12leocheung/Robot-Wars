using UnityEngine;

public enum Difficulty { Easy, Normal, Hard }
public enum CameraView { ThirdPerson, FirstPerson, Arena }

/// <summary>Everything chosen in the start and settings menus. Remembered between sessions.</summary>
public static class MatchSettings
{
    public const int MinBots = 2, MaxBots = 6;
    public static readonly int[] MinuteChoices = { 1, 2, 3, 4, 5, 7, 10 };
    public static readonly int[] RoundChoices = { 1, 3, 5, 7, 9 };

    public static int Bots = 2;                       // robots in the arena, the player included
    public static Difficulty Level = Difficulty.Normal;
    public static bool HouseRobots = true;
    public static bool Obstacles = true;
    public static int Minutes = 3;
    public static int Rounds = 1;                     // more than one round is a tournament
    public static string PlayerRobot = "";            // empty = random

    public static CameraView View = CameraView.ThirdPerson;
    public static bool StatsAlwaysOn = false;
    public static bool DriveAssist = true;
    public static bool RayTracing = true;
    public static bool KeepDebris = true;             // torn-off parts stay for the whole fight
    public static int Volume = 7;                     // 0 to 10

    public static float MatchSeconds { get { return Mathf.Max(30f, Minutes * 60f); } }

    /// <summary>How hard computer drivers hit the player.</summary>
    public static float EnemyDamageScale { get { return Level == Difficulty.Easy ? 0.65f : (Level == Difficulty.Hard ? 1.2f : 1f); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Load()
    {
        Bots = Mathf.Clamp(PlayerPrefs.GetInt("RW_Bots", 2), MinBots, MaxBots);
        Level = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("RW_Level", 1), 0, 2);
        HouseRobots = PlayerPrefs.GetInt("RW_House", 1) == 1;
        Obstacles = PlayerPrefs.GetInt("RW_Obstacles", 1) == 1;
        Minutes = Mathf.Clamp(PlayerPrefs.GetInt("RW_Minutes", 3), 1, 10);
        Rounds = Mathf.Clamp(PlayerPrefs.GetInt("RW_Rounds", 1), 1, 9);
        PlayerRobot = PlayerPrefs.GetString("RW_Robot", "");
        View = (CameraView)Mathf.Clamp(PlayerPrefs.GetInt("RW_View", 0), 0, 2);
        StatsAlwaysOn = PlayerPrefs.GetInt("RW_Stats", 0) == 1;
        DriveAssist = PlayerPrefs.GetInt("RW_Assist", 1) == 1;
        RayTracing = PlayerPrefs.GetInt("RW_Rays", 1) == 1;
        KeepDebris = PlayerPrefs.GetInt("RW_Debris", 1) == 1;
        Volume = Mathf.Clamp(PlayerPrefs.GetInt("RW_Volume", 7), 0, 10);
    }

    public static void Save()
    {
        PlayerPrefs.SetInt("RW_Bots", Bots);
        PlayerPrefs.SetInt("RW_Level", (int)Level);
        PlayerPrefs.SetInt("RW_House", HouseRobots ? 1 : 0);
        PlayerPrefs.SetInt("RW_Obstacles", Obstacles ? 1 : 0);
        PlayerPrefs.SetInt("RW_Minutes", Minutes);
        PlayerPrefs.SetInt("RW_Rounds", Rounds);
        PlayerPrefs.SetString("RW_Robot", PlayerRobot);
        PlayerPrefs.SetInt("RW_View", (int)View);
        PlayerPrefs.SetInt("RW_Stats", StatsAlwaysOn ? 1 : 0);
        PlayerPrefs.SetInt("RW_Assist", DriveAssist ? 1 : 0);
        PlayerPrefs.SetInt("RW_Rays", RayTracing ? 1 : 0);
        PlayerPrefs.SetInt("RW_Debris", KeepDebris ? 1 : 0);
        PlayerPrefs.SetInt("RW_Volume", Volume);
        PlayerPrefs.Save();
    }

    public static string ViewName(CameraView v)
    {
        return v == CameraView.ThirdPerson ? "THIRD PERSON" : (v == CameraView.FirstPerson ? "FIRST PERSON" : "ARENA CAMERA");
    }
}
