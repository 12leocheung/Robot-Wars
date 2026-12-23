using System.Collections.Generic;
using UnityEngine;

/// <summary>A tournament over several rounds. All the robots enter. Each round the player fights some of them while the others
/// fight their own heats, everyone scores points, and the top of the table after the last round is champion.</summary>
public class Championship
{
    public class Entry
    {
        public string name;
        public bool isPlayer;
        public int points, wins, kos, met;
    }

    /// <summary>The tournament being played, or null for a single battle.</summary>
    public static Championship Current;

    public const int WinPoints = 3, SecondPoints = 1, KoPoints = 1;

    public int rounds, round = 1;
    public string playerRobot;
    public readonly List<Entry> table = new List<Entry>();

    public bool Finished { get { return round > rounds; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Current = null; }

    public Championship(int rounds, string player, List<string> robots)
    {
        this.rounds = rounds;
        playerRobot = player;
        foreach (string r in robots) table.Add(new Entry { name = r, isPlayer = r == player });
    }

    /// <summary>Robots the player has met least come first. The last round is against the leaders.</summary>
    public List<string> PickOpponents(int count)
    {
        List<Entry> pool = table.FindAll(e => !e.isPlayer);
        Shuffle(pool);
        if (round == rounds) Sort(pool);
        else StableSort(pool, (a, b) => a.met.CompareTo(b.met));
        List<string> names = new List<string>();
        for (int i = 0; i < count && i < pool.Count; i++) names.Add(pool[i].name);
        return names;
    }

    /// <summary>Scores the player's fight (best robot first), plays the other heats and moves on to the next round.</summary>
    public void Record(List<string> order, Dictionary<string, int> kos)
    {
        Score(order, kos);
        foreach (string n in order) Find(n).met++;
        List<Entry> rest = table.FindAll(e => !order.Contains(e.name));
        Shuffle(rest);
        int size = Mathf.Max(2, order.Count);
        while (rest.Count >= 2)
        {
            int n = Mathf.Min(size, rest.Count);
            List<string> heat = new List<string>();
            Dictionary<string, int> heatKos = new Dictionary<string, int>();
            for (int i = 0; i < n; i++) heat.Add(rest[i].name);
            rest.RemoveRange(0, n);
            for (int i = 1; i < n; i++)
            {
                if (Random.value > 0.6f) continue; // the others go to the judges
                string by = heat[Random.Range(0, i)];
                int c;
                heatKos.TryGetValue(by, out c);
                heatKos[by] = c + 1;
            }
            Score(heat, heatKos);
        }
        foreach (Entry e in rest) e.points += SecondPoints; // odd one out gets a bye
        round++;
        Sort(table);
    }

    void Score(List<string> order, Dictionary<string, int> kos)
    {
        for (int i = 0; i < order.Count; i++)
        {
            Entry e = Find(order[i]);
            if (i == 0) { e.points += WinPoints; e.wins++; }
            else if (i == 1 && order.Count > 2) e.points += SecondPoints;
            int k;
            if (kos.TryGetValue(e.name, out k)) { e.kos += k; e.points += k * KoPoints; }
        }
    }

    public Entry Find(string name) { return table.Find(e => e.name == name); }
    public int PlayerPlace { get { return table.FindIndex(e => e.isPlayer) + 1; } }

    static void Sort(List<Entry> l)
    {
        StableSort(l, (a, b) => a.points != b.points ? b.points - a.points : (a.wins != b.wins ? b.wins - a.wins : b.kos - a.kos));
    }

    static void StableSort(List<Entry> l, System.Comparison<Entry> by)
    {
        for (int i = 1; i < l.Count; i++)
            for (int j = i; j > 0 && by(l[j - 1], l[j]) > 0; j--) { Entry t = l[j]; l[j] = l[j - 1]; l[j - 1] = t; }
    }

    static void Shuffle(List<Entry> l)
    {
        for (int i = l.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); Entry t = l[i]; l[i] = l[j]; l[j] = t; }
    }
}
