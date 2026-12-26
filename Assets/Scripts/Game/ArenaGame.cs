using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Runs the show: start menu, countdown, a fight between two to six robots, the judges, and tournaments over several rounds.</summary>
public class ArenaGame : MonoBehaviour
{
    public static ArenaGame Instance { get; private set; }

    public class Fighter
    {
        public string name, outcome = "";
        public GameObject go;
        public RobotHealth health;
        public RobotController control;
        public bool isPlayer, isOut;
        public float down;      // seconds without being able to move
        public float still;     // seconds in the same place
        public Vector3 spot;
        public Vector3 nose;
        public int kos;
        public int outOrder;    // 1 = first one out
    }

    enum State { Menu, LineUp, Countdown, Fight, Over, Results }

    const float CountOut = 10f, StillFor = 5f;
    // The scene is reloaded for every fight so the arena starts clean. This says what to do after the reload.
    private static bool fightNext;

    public readonly List<Fighter> fighters = new List<Fighter>();
    public float TimeLeft { get; private set; }
    /// <summary>The pit can only be opened once the first quarter of the match is over.</summary>
    public bool PitArmed { get { return state != State.Fight || TimeLeft < MatchSettings.MatchSeconds * 0.75f; } }
    public bool Fighting { get { return state == State.Fight; } }

    private State state;
    private ArenaHUD hud;
    private ArenaMenus menus;
    private ArenaCamera follow;
    private Fighter player;
    private GameObject preview;
    private Transform previewSpot;
    private readonly List<GameObject> prefabs = new List<GameObject>();
    private float timer;
    private int outs, countShown;
    private bool counting, paused, pitNews, pitOpenNews;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { fightNext = false; }

    /// <summary>Loads the arena and goes straight into a fight with the current settings.</summary>
    public static void LoadFight() { fightNext = true; Reload(); }
    public static void LoadMenu() { fightNext = false; Championship.Current = null; Reload(); }
    static void Reload() { Time.timeScale = 1f; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
    }

    void OnEnable() { HouseRobot.OnKnockedOut += HouseRobotOut; }
    void OnDisable() { HouseRobot.OnKnockedOut -= HouseRobotOut; }
    void HouseRobotOut(HouseRobot h) { if (hud != null) hud.Announce(h.DisplayName + " IS OUT OF ACTION!"); }

    void Start()
    {
        ArenaFX.Ensure();
        GameAudio.Ensure();
        SouthWallFade.Ensure();
        gameObject.AddComponent<ResolutionCap>();
        ApplyArenaOptions();

        prefabs.AddRange(Resources.LoadAll<GameObject>("Robots"));
        prefabs.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
        if (prefabs.Count < 2) { Debug.LogError("ArenaGame: needs at least two robot prefabs in Resources/Robots"); return; }

        Camera cam = Camera.main;
        if (cam != null)
        {
            follow = cam.GetComponent<ArenaCamera>();
            if (follow == null) follow = cam.gameObject.AddComponent<ArenaCamera>();
        }
        menus = gameObject.AddComponent<ArenaMenus>();
        menus.Init(prefabs.ConvertAll(g => g.name));
        menus.OnStart = StartFromMenu;
        menus.OnResume = () => SetPaused(false);
        menus.OnQuitToMenu = LoadMenu;
        menus.OnRobotChanged = ShowPreview;
        menus.Preview = () => preview;

        if (fightNext) { fightNext = false; BeginFight(); }
        else
        {
            state = State.Menu;
            previewSpot = new GameObject("PreviewSpot").transform;
            previewSpot.position = new Vector3(0f, 0.3f, 0f);
            if (follow != null) { follow.orbit = previewSpot; follow.showcase = true; }
            ShowPreview();
            menus.ShowStart();
        }
    }

    /// <summary>Removes the house robots or the obstacles if they are switched off.</summary>
    static void ApplyArenaOptions()
    {
        if (!MatchSettings.HouseRobots) Hide("HouseRobots");
        if (MatchSettings.Obstacles) return;
        foreach (string n in new[] { "FlamePit", "ArenaSpikes", "FloorFlipper", "ArenaTyre" }) Hide(n);
    }

    public void Announce(string text) { if (hud != null) hud.Announce(text); }

    static void Hide(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null) go.SetActive(false);
    }

    // ------------------------------------------------------------------ menu

    void ShowPreview()
    {
        if (preview != null) { preview.SetActive(false); Destroy(preview); }
        GameObject pf = prefabs.Find(g => g.name == MatchSettings.PlayerRobot);
        if (pf == null) pf = prefabs[Random.Range(0, prefabs.Count)];
        preview = Instantiate(pf, new Vector3(0f, 0.31f, 0f), Quaternion.identity);
        preview.name = "Preview";
        preview.GetComponent<RobotController>().inputEnabled = false;
    }

    void StartFromMenu()
    {
        MatchSettings.Save();
        string mine = MatchSettings.PlayerRobot;
        if (!prefabs.Exists(g => g.name == mine)) mine = preview != null ? preview.GetComponent<RobotConfig>().robotName : prefabs[0].name;
        Championship.Current = MatchSettings.Rounds > 1 ? new Championship(MatchSettings.Rounds, mine, prefabs.ConvertAll(g => g.name)) : null;
        singleRobot = mine;
        LoadFight();
    }

    private static string singleRobot = "";

    // ------------------------------------------------------------------ fight

    void BeginFight()
    {
        Championship cup = Championship.Current;
        string mine = cup != null ? cup.playerRobot : singleRobot;
        if (!prefabs.Exists(g => g.name == mine)) mine = prefabs.Exists(g => g.name == MatchSettings.PlayerRobot) ? MatchSettings.PlayerRobot : prefabs[Random.Range(0, prefabs.Count)].name;
        singleRobot = mine;
        int count = Mathf.Clamp(MatchSettings.Bots, MatchSettings.MinBots, Mathf.Min(MatchSettings.MaxBots, prefabs.Count));

        List<string> names;
        if (cup != null) names = cup.PickOpponents(count - 1);
        else
        {
            names = new List<string>();
            List<GameObject> pool = prefabs.FindAll(g => g.name != mine);
            while (names.Count < count - 1) { int i = Random.Range(0, pool.Count); names.Add(pool[i].name); pool.RemoveAt(i); }
        }
        names.Insert(0, mine);

        float radius = count > 4 ? 3.4f : 3.1f;
        for (int i = 0; i < count; i++) Spawn(names[i], i, count, radius);
        player = fighters[0];

        if (follow != null) follow.Follow(player.go.transform);
        hud = gameObject.AddComponent<ArenaHUD>();
        hud.Init(this, player, fighters);
        hud.SetVisible(false);

        TimeLeft = MatchSettings.MatchSeconds;
        state = State.LineUp;
        List<RobotConfig> line = fighters.ConvertAll(f => f.health.config);
        menus.ShowLineUp(cup != null ? (cup.round == cup.rounds ? "THE FINAL ROUND" : "ROUND " + cup.round + " OF " + cup.rounds) : "TONIGHT'S FIGHT", line, Ready);
        if (follow != null) follow.showcase = false;
        if (follow != null) follow.orbit = lineSpot = new GameObject("LineUpSpot").transform;
        if (lineSpot != null) lineSpot.position = new Vector3(0f, 0.3f, 0f);
    }

    private Transform lineSpot;

    /// <summary>The player has seen who is in the arena and presses READY.</summary>
    public void Ready()
    {
        if (state != State.LineUp) return;
        menus.Close();
        if (follow != null) { follow.orbit = null; follow.Follow(player.go.transform); }
        hud.SetVisible(true);
        state = State.Countdown;
        timer = 4f;
        countShown = 4;
        pauseFrame = Time.frameCount;
    }

    void Spawn(string robot, int i, int count, float radius)
    {
        float a = Mathf.PI + i * Mathf.PI * 2f / count;
        Vector3 pos = new Vector3(Mathf.Cos(a) * radius, 0.33f, Mathf.Sin(a) * radius);
        GameObject go = Instantiate(prefabs.Find(g => g.name == robot), pos, Quaternion.LookRotation(new Vector3(-pos.x, 0f, -pos.z)));
        go.name = (i == 0 ? "Player_" : "Enemy_") + robot;
        Fighter f = new Fighter { name = robot, go = go, isPlayer = i == 0, health = go.GetComponent<RobotHealth>(), control = go.GetComponent<RobotController>() };
        f.control.inputEnabled = false;
        f.health.isPlayer = f.isPlayer;
        if (f.isPlayer)
        {
            f.control.wallEscapeAssist = true;
            go.AddComponent<RobotPlayerInput>().controller = f.control;
        }
        else go.AddComponent<RobotBrain>().controller = f.control;
        f.health.OnDied += h => Out(f, h.transform.position.y < -0.8f ? "FELL IN THE PIT" : "DESTROYED");
        fighters.Add(f);
    }

    /// <summary>A robot leaves the fight. Whoever hit it last gets the knockout.</summary>
    void Out(Fighter f, string how)
    {
        if (f.isOut || state != State.Fight) return;
        f.isOut = true;
        f.outOrder = ++outs;
        f.outcome = how;
        RobotHealth by = f.health.LastAttacker;
        if (by != null && Time.time - f.health.LastAttackedAt < 12f)
        {
            Fighter k = fighters.Find(x => x.health == by);
            if (k != null && !k.isOut) k.kos++;
        }
        f.control.inputEnabled = false;
        if (!f.isPlayer) hud.Announce(f.name.ToUpperInvariant() + ": " + how);
        // Let a knockout that takes both robots register before deciding.
        if (f.isPlayer || fighters.FindAll(x => !x.isOut).Count < 2) { state = State.Over; timer = 0.15f; pendingEnd = true; }
    }

    private bool pendingEnd;
    private int pauseFrame = -1;

    /// <summary>A robot that cannot move under its own power is counted out after ten seconds.</summary>
    void UpdateCountOut()
    {
        Fighter worst = null;
        for (int i = 0; i < fighters.Count; i++)
        {
            Fighter f = fighters[i];
            if (f.isOut) continue;
            f.down = Immobile(f) ? f.down + Time.deltaTime : 0f;
            if (f.down >= CountOut) { Out(f, "IMMOBILISED"); if (state != State.Fight) return; continue; }
            if (f.down > 2f && (worst == null || f.isPlayer || (!worst.isPlayer && f.down > worst.down))) worst = f;
        }
        if (worst != null)
        {
            counting = true;
            string who = worst.isPlayer ? "YOU ARE" : worst.name.ToUpperInvariant() + " IS";
            string tip = "";
            if (worst.isPlayer && worst.control.DriveLost) tip = worst.control.config.tracked ? "BOTH TRACKS ARE GONE" : "NO WHEELS LEFT";
            else if (worst.isPlayer && !worst.control.NeedsRighting && !worst.control.powerCut) tip = "SHOW SOME MOVEMENT!";
            else if (worst.isPlayer && worst.control.NeedsRighting && !worst.control.powerCut)
                tip = worst.control.config.weaponType == WeaponType.Flipper ? "FIRE THE FLIPPER TO JUMP BACK OVER - IT MAY TAKE A FEW GOES" : worst.control.CanSelfRight ? "HOLD THE WEAPON BUTTON TO LEVER YOURSELF OVER" : "ROCK THE STEERING TO ROLL OVER";
            hud.SetCount(who + " BEING COUNTED OUT:  " + Mathf.CeilToInt(CountOut - worst.down), tip);
        }
        else if (counting) { counting = false; hud.SetCount("", ""); }
    }

    static bool Immobile(Fighter f)
    {
        RobotController c = f.control;
        // Not going anywhere: the referee starts to count after five seconds in one spot. Being held by a claw does not count.
        Vector3 p = f.go.transform.position, n = f.go.transform.forward;
        if ((p - f.spot).sqrMagnitude > 0.5f * 0.5f || Vector3.Angle(n, f.nose) > 40f || Time.time < c.HeldUntil || c.Gripping) { f.spot = p; f.nose = n; f.still = 0f; }
        else f.still += Time.deltaTime;
        return c.powerCut || c.NeedsRighting || c.DriveLost || f.still > StillFor;
    }

    /// <summary>What the judges see: how hard a robot fought and what is left of it.</summary>
    float JudgeScore(Fighter f)
    {
        float total = 0f;
        foreach (Fighter x in fighters) total += x.health.DamageDealt;
        return f.health.HealthFraction * 50f + (total > 1f ? f.health.DamageDealt / total * 50f * Mathf.Min(2, fighters.Count - 1) : 0f);
    }

    void EndFight(string how)
    {
        state = State.Over;
        pendingEnd = false;
        hud.SetCount("", "");
        List<Fighter> order = new List<Fighter>(fighters);
        Dictionary<Fighter, float> score = new Dictionary<Fighter, float>();
        foreach (Fighter f in fighters) score[f] = JudgeScore(f);
        order.Sort((a, b) =>
        {
            if (a.isOut != b.isOut) return a.isOut ? 1 : -1;
            if (a.isOut) return b.outOrder.CompareTo(a.outOrder);
            return score[b].CompareTo(score[a]);
        });
        fighters.Clear();
        fighters.AddRange(order);
        bool won = order[0] == player;
        if (order[0].outcome == "") order[0].outcome = how != "" ? how : (fighters.FindAll(f => !f.health.IsDead).Count > 1 ? "STILL RUNNING" : "LAST ONE RUNNING");
        foreach (Fighter f in order)
        {
            if (f.outcome == "") f.outcome = "STILL RUNNING";
            f.control.inputEnabled = false;
            RobotPlayerInput pin = f.go.GetComponent<RobotPlayerInput>();
            if (pin != null) pin.enabled = false;
            RobotBrain brain = f.go.GetComponent<RobotBrain>();
            if (brain != null) brain.enabled = false;
        }
        if (Championship.Current != null)
        {
            Dictionary<string, int> kos = new Dictionary<string, int>();
            foreach (Fighter f in order) kos[f.name] = f.kos;
            Championship.Current.Record(order.ConvertAll(f => f.name), kos);
        }
        hud.ShowVerdict(won, won ? (how == "" ? "KNOCKOUT" : how) : (player.isOut ? player.outcome : how));
        GameAudio.Say("cease");
        // Slow motion finish.
        Time.timeScale = 0.35f;
        timer = 3.6f;
        state = State.Over;
    }

    void ShowResults()
    {
        state = State.Results;
        Time.timeScale = 1f;
        hud.HideVerdict();
        Championship cup = Championship.Current;
        bool won = fighters[0] == player;
        List<ArenaMenus.Line> lines = new List<ArenaMenus.Line>();
        if (cup == null)
        {
            foreach (Fighter f in fighters)
                lines.Add(new ArenaMenus.Line { name = f.name, player = f.isPlayer, cells = new[] { Mathf.RoundToInt(f.health.DamageDealt).ToString(), f.kos.ToString(), f.outcome } });
            menus.ShowResults(won ? "YOU WIN!" : "YOU LOSE", won ? ArenaUI.Amber : ArenaUI.Red, won ? "YOUR ROBOT RULES THE ARENA" : "BACK TO THE WORKSHOP",
                new[] { "DAMAGE DONE", "KNOCKOUTS", "OUTCOME" }, lines, "FIGHT AGAIN", LoadFight);
            return;
        }
        foreach (Championship.Entry e in cup.table)
            lines.Add(new ArenaMenus.Line { name = e.name, player = e.isPlayer, cells = new[] { e.wins.ToString(), e.kos.ToString(), e.points.ToString() } });
        string[] heads = { "WINS", "KNOCKOUTS", "POINTS" };
        if (cup.Finished)
        {
            bool champion = cup.PlayerPlace == 1;
            menus.ShowResults(champion ? "TOURNAMENT CHAMPION!" : "TOURNAMENT OVER", champion ? ArenaUI.Amber : ArenaUI.Bone,
                champion ? "YOU TAKE THE TROPHY" : cup.table[0].name.ToUpperInvariant() + " TAKES THE TROPHY.  YOU FINISHED NUMBER " + cup.PlayerPlace,
                heads, lines, "NEW TOURNAMENT", () =>
                {
                    Championship.Current = new Championship(cup.rounds, cup.playerRobot, prefabs.ConvertAll(g => g.name));
                    LoadFight();
                });
        }
        else
        {
            string next = cup.round == cup.rounds ? "THE FINAL ROUND" : "ROUND " + cup.round;
            menus.ShowResults(won ? "ROUND WON" : "ROUND LOST", won ? ArenaUI.Amber : ArenaUI.Red, "ROUND " + (cup.round - 1) + " OF " + cup.rounds + " IS OVER.  YOU ARE NUMBER " + cup.PlayerPlace, heads, lines, "ON TO " + next, LoadFight);
        }
    }

    void SetPaused(bool on)
    {
        paused = on;
        pauseFrame = Time.frameCount;
        Time.timeScale = on ? 0f : 1f;
        AudioListener.pause = on;
        if (on) menus.ShowPause(); else menus.Close();
    }

    void Update()
    {
        if (paused || Time.frameCount == pauseFrame) return;
        if (state != State.Menu && state != State.LineUp && state != State.Results && RWInput.CameraPressed)
        {
            MatchSettings.View = (CameraView)(((int)MatchSettings.View + 1) % 3);
            MatchSettings.Save();
            hud.Announce(MatchSettings.ViewName(MatchSettings.View));
        }
        switch (state)
        {
            case State.Countdown:
                if (RWInput.PausePressed) { SetPaused(true); return; }
                timer -= Time.deltaTime;
                int n = Mathf.CeilToInt(timer);
                if (n != countShown && n > 0) { countShown = n; hud.Punch(n.ToString(), ArenaUI.Bone); GameAudio.Say(n == 3 ? "three" : (n == 2 ? "two" : "one")); }
                if (timer > 0f) break;
                hud.Punch("ACTIVATE!", ArenaUI.Amber);
                GameAudio.Say("activate");
                foreach (Fighter f in fighters) { f.control.inputEnabled = true; f.spot = f.go.transform.position; f.nose = f.go.transform.forward; }
                state = State.Fight;
                break;
            case State.Fight:
                if (RWInput.PausePressed) { SetPaused(true); return; }
                TimeLeft = Mathf.Max(0f, TimeLeft - Time.deltaTime);
                if (!pitNews && PitArmed && MatchSettings.Obstacles) { pitNews = true; hud.Announce("PIT RELEASE ARMED"); }
                if (!pitOpenNews && ArenaHazards.PitOpen) { pitOpenNews = true; hud.Announce("THE PIT IS OPEN!"); }
                UpdateCountOut();
                if (state == State.Fight && TimeLeft <= 0f) EndFight("JUDGES' DECISION");
                break;
            case State.Over:
                timer -= Time.unscaledDeltaTime;
                if (timer > 0f) break;
                if (pendingEnd) EndFight(""); else ShowResults();
                break;
        }
    }
}
