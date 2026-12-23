using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Runs one arena fight: picks two random robots, spawns them and decides the winner.</summary>
public class ArenaGame : MonoBehaviour
{
    public static ArenaGame Instance { get; private set; }

    private GameObject playerObj, enemyObj;
    private RobotHealth playerHealth, enemyHealth;
    private ArenaHUD hud;
    private bool roundOver;
    private float overTimer;
    private float playerDown, enemyDown;
    private bool counting;
    const float CountOut = 10f;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
    }

    void Start()
    {
        ArenaFX.Ensure();
        SpawnFighters();
        SetupCamera();
        SouthWallFade.Ensure();
        gameObject.AddComponent<ResolutionCap>();

        hud = gameObject.AddComponent<ArenaHUD>();
        if (playerHealth != null && enemyHealth != null)
        {
            hud.Init(playerHealth, enemyHealth, playerHealth.config, enemyHealth.config);
        }
        else
        {
            hud.SetBanner("NO ROBOTS FOUND", new Color(1f, 0.3f, 0.25f));
        }
    }

    void SpawnFighters()
    {
        GameObject[] prefabs = Resources.LoadAll<GameObject>("Robots");
        List<GameObject> pool = new List<GameObject>();
        foreach (GameObject p in prefabs)
        {
            if (p != null) pool.Add(p);
        }
        pool.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
        if (pool.Count == 0)
        {
            Debug.LogError("ArenaGame: no robot prefabs in Resources/Robots");
            return;
        }

        // Pick a random robot for the player and a different random robot for the enemy.
        int pi = Random.Range(0, pool.Count);
        int ei = Random.Range(0, pool.Count - 1);
        if (ei >= pi) ei++;
        if (pool.Count == 1) ei = pi;

        playerObj = Instantiate(pool[pi], new Vector3(-3f, 0.33f, 0f), Quaternion.Euler(0f, 90f, 0f));
        playerObj.name = "Player_" + pool[pi].name;
        enemyObj = Instantiate(pool[ei], new Vector3(3f, 0.33f, 0f), Quaternion.Euler(0f, -90f, 0f));
        enemyObj.name = "Enemy_" + pool[ei].name;

        playerHealth = playerObj.GetComponent<RobotHealth>();
        enemyHealth = enemyObj.GetComponent<RobotHealth>();
        RobotController pc = playerObj.GetComponent<RobotController>();
        RobotController ec = enemyObj.GetComponent<RobotController>();

        if (pc != null)
        {
            pc.inputEnabled = true;
            pc.wallEscapeAssist = true;
        }
        if (ec != null) ec.inputEnabled = true;
        RobotPlayerInput pin = playerObj.AddComponent<RobotPlayerInput>();
        pin.controller = pc;
        RobotBrain brain = enemyObj.AddComponent<RobotBrain>();
        brain.controller = ec;
        brain.target = playerObj.transform;

        // Opponents for weapon hit checks.
        if (pc != null) pc.opponent = enemyHealth;
        if (ec != null) ec.opponent = playerHealth;

        if (playerHealth != null) playerHealth.OnDied += OnRobotDied;
        if (enemyHealth != null) enemyHealth.OnDied += OnRobotDied;
    }

    void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        ArenaCamera follow = cam.GetComponent<ArenaCamera>();
        if (follow == null) follow = cam.gameObject.AddComponent<ArenaCamera>();
        if (playerObj != null && enemyObj != null)
            follow.SetTargets(playerObj.transform, enemyObj.transform);
    }

    void OnRobotDied(RobotHealth dead)
    {
        if (roundOver) return;
        roundOver = true;

        EndRound(dead == enemyHealth);
    }

    /// <summary>A robot that cannot move under its own power is counted out after ten seconds.</summary>
    void UpdateCountOut()
    {
        if (playerHealth == null || enemyHealth == null || hud == null) return;
        playerDown = Immobile(playerHealth) ? playerDown + Time.deltaTime : 0f;
        enemyDown = Immobile(enemyHealth) ? enemyDown + Time.deltaTime : 0f;
        float t = Mathf.Max(playerDown, enemyDown);
        if (t >= CountOut)
        {
            // Both stopped: the robot in better shape wins.
            bool both = playerDown > 0f && enemyDown > 0f;
            roundOver = true;
            EndRound(both ? playerHealth.HealthFraction >= enemyHealth.HealthFraction : enemyDown >= CountOut);
        }
        else if (t > 2f)
        {
            counting = true;
            hud.SetBanner("IMMOBILISED  " + Mathf.CeilToInt(CountOut - t), new Color(1f, 0.75f, 0.3f));
        }
        else if (counting)
        {
            counting = false;
            hud.ClearBanner();
        }
    }

    static bool Immobile(RobotHealth h)
    {
        RobotController c = h.GetComponent<RobotController>();
        if (c == null || h.IsDead) return false;
        return c.powerCut || (c.GroundedWheels == 0 && c.body.linearVelocity.magnitude < 0.5f);
    }

    void EndRound(bool playerWon)
    {
        if (hud != null)
        {
            hud.SetBanner(playerWon ? "YOU WIN!" : "YOU LOSE", playerWon ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.3f, 0.25f));
        }

        if (playerObj != null)
        {
            RobotController pc = playerObj.GetComponent<RobotController>();
            if (pc != null) pc.inputEnabled = false;
            RobotPlayerInput pin = playerObj.GetComponent<RobotPlayerInput>();
            if (pin != null) pin.enabled = false;
        }
        if (enemyObj != null)
        {
            RobotController ec = enemyObj.GetComponent<RobotController>();
            if (ec != null) ec.inputEnabled = false;
            RobotBrain brain = enemyObj.GetComponent<RobotBrain>();
            if (brain != null) brain.enabled = false;
        }

        // Slow motion finish.
        Time.timeScale = 0.35f;
        overTimer = 0f;
    }

    void Update()
    {
        if (!roundOver) UpdateCountOut();
        if (roundOver)
        {
            overTimer += Time.unscaledDeltaTime;
            if (overTimer > 2.2f) Time.timeScale = 1f;
        }
        if (RWInput.RestartPressed)
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
