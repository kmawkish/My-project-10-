using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Timed runs with medals, marker scoring, a ghost of your best run and replays.
[DefaultExecutionOrder(50)]
public class DriftRun : MonoBehaviour
{
    public enum State { Free, Countdown, Running, Finished, Replay }

    [Serializable] public struct Frame { public Vector3 p; public Quaternion r; public float steer, spin, slip, rpm; }
    [Serializable] class Recording { public List<Frame> frames = new List<Frame>(); }

    [Header("Game")]
    public DriftCar car;
    public DriftScore score;
    public DriftInput input;
    public DriftCamera followCam;

    [Header("Scene")]
    public Transform zonesRoot;
    public Transform ghost;
    public Text timerText, messageText;

    [Header("Targets per track: oval, skidpad, clover, snake")]
    public float runSeconds = 60f;
    public float[] bronze = { 3000, 2500, 3000, 3000 };
    public float[] silver = { 7000, 6000, 7000, 7000 };
    public float[] gold = { 13000, 11000, 13000, 13000 };

    public State Current { get; private set; }
    public int Track { get; private set; } = -1;
    public float LastScore { get; private set; }
    public int LastMedal { get; private set; }
    public bool NewBest { get; private set; }
    public int LastUnlocked { get; private set; }
    public bool HasReplay => take.frames.Count > 10;
    public event Action Finished;

    const float Step = 0.04f;
    DriftZone[] zones = new DriftZone[0];
    Recording take = new Recording(), best = new Recording();
    float countdown, elapsed, messageTime, sample, playTime, shotTime;
    int shot = -1, shownSecond = -1;
    Vector3 trackside;

    // Slot 0 is now the sea platform. It has its own records so old oval times and ghosts don't carry over.
    static string Key(int track) => track == 0 ? "sea" : track.ToString();

    public static float Best(int track) => PlayerPrefs.GetFloat("drift.best." + Key(track), 0);
    public static int Medal(int track) => PlayerPrefs.GetInt("drift.medal." + Key(track), 0);
    // Medals already won on the oval still count towards unlocks.
    public static int TotalMedals { get { int n = PlayerPrefs.GetInt("drift.medal.0", 0); for (int i = 0; i < 4; i++) n += Medal(i); return n; } }

    static string GhostPath(int track) => Path.Combine(Application.persistentDataPath, "drift_ghost_" + Key(track) + ".json");

    void Awake()
    {
        if (zonesRoot) zones = zonesRoot.GetComponentsInChildren<DriftZone>(true);
    }

    public void Begin(int track)
    {
        Abort();
        Track = track;
        Current = State.Countdown;
        countdown = 3f; elapsed = sample = 0;
        take = new Recording();
        best = new Recording();
        if (File.Exists(GhostPath(track))) JsonUtility.FromJsonOverwrite(File.ReadAllText(GhostPath(track)), best);
        score.Clear();
        foreach (var z in zones) z.Rearm();
        input.Locked = true;
    }

    // Back to free driving.
    public void Abort()
    {
        if (Current == State.Replay) StopReplay();
        if (Current != State.Free) score.Clear();
        Current = State.Free;
        Track = -1;
        input.Locked = false;
        if (ghost) ghost.gameObject.SetActive(false);
        if (timerText) timerText.text = "";
        if (messageText) messageText.text = "";
    }

    void Show(string text, float seconds)
    {
        messageText.text = text;
        messageTime = seconds;
    }

    void Update()
    {
        if (messageTime > 0 && (messageTime -= Time.deltaTime) <= 0) messageText.text = "";

        if (input.OnFoot && (Current == State.Countdown || Current == State.Running)) Abort();

        if (Current == State.Countdown && Time.timeScale > 0)
        {
            countdown -= Time.deltaTime;
            Show(Mathf.CeilToInt(countdown).ToString(), 0.5f);
            if (countdown <= 0)
            {
                Current = State.Running;
                input.Locked = false;
                Show("GO", 1f);
            }
        }
        int second = Current == State.Running ? Mathf.CeilToInt(runSeconds - elapsed) : -1;
        if (second != shownSecond) { shownSecond = second; timerText.text = second >= 0 ? second.ToString() : ""; }
        if (Current == State.Replay) PlayReplay(Time.deltaTime);
    }

    void FixedUpdate()
    {
        if (Current == State.Replay || Current == State.Finished || Current == State.Countdown || input.OnFoot) return;

        foreach (var z in zones)
        {
            float points = z.Check(car);
            if (points <= 0) continue;
            score.AddMove(z.kind == DriftZone.Kind.Apex ? "APEX" : "SWEEP", points);
            
        }

        if (Current != State.Running) return;
        float dt = Time.fixedDeltaTime;
        elapsed += dt;
        sample -= dt;
        if (sample <= 0)
        {
            sample += Step;
            take.frames.Add(new Frame { p = car.transform.position, r = car.transform.rotation,
                steer = car.SteerAngle, spin = car.WheelSpeed, slip = car.RearSlip, rpm = car.Rpm });
        }
        Chase(dt);
        if (elapsed >= runSeconds) Finish();
    }

    // Ghost of the best run. Drifting close to it earns extra points.
    void Chase(float dt)
    {
        if (!ghost) return;
        int i = (int)(elapsed / Step);
        bool active = i + 1 < best.frames.Count;
        ghost.gameObject.SetActive(active);
        if (!active) return;
        float t = elapsed / Step - i;
        var a = best.frames[i];
        var b = best.frames[i + 1];
        ghost.SetPositionAndRotation(Vector3.Lerp(a.p, b.p, t), Quaternion.Slerp(a.r, b.r, t));
        float distance = Vector3.Distance(car.transform.position, ghost.position);
        if (distance < 8f && a.slip > 0.2f && Mathf.Abs(car.DriftAngle) > 15f && car.SpeedKmh > 30f)
        {
            score.AddBonus(Mathf.Lerp(250f, 50f, distance / 8f) * dt);
            if (messageTime <= 0) Show("CHASE", 0.1f);
        }
    }

    void Finish()
    {
        score.Bank();
        Current = State.Finished;
        input.Locked = true;
        if (ghost) ghost.gameObject.SetActive(false);
        messageText.text = "";
        timerText.text = "";

        LastScore = score.Total;
        LastMedal = LastScore >= gold[Track] ? 3 : LastScore >= silver[Track] ? 2 : LastScore >= bronze[Track] ? 1 : 0;
        int before = TotalMedals;
        if (LastMedal > Medal(Track)) PlayerPrefs.SetInt("drift.medal." + Key(Track), LastMedal);
        LastUnlocked = TotalMedals - before;
        NewBest = LastScore > Best(Track);
        if (NewBest)
        {
            PlayerPrefs.SetFloat("drift.best." + Key(Track), LastScore);
            File.WriteAllText(GhostPath(Track), JsonUtility.ToJson(take));
        }
        PlayerPrefs.Save();
        if (Finished != null) Finished();
    }

    public void StartReplay()
    {
        if (!HasReplay) return;
        Current = State.Replay;
        playTime = 0; shot = -1; shotTime = 0;
        input.Locked = true;
        car.Replaying = true;
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true;
        followCam.enabled = false;
        foreach (var t in car.skidTrails) t.Clear();
        PlayReplay(0);
    }

    public void StopReplay()
    {
        if (Current != State.Replay) return;
        var body = car.GetComponent<Rigidbody>();
        var last = take.frames[take.frames.Count - 1];
        car.transform.SetPositionAndRotation(last.p, last.r);
        body.position = last.p; body.rotation = last.r;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        car.Pose(0, 0, 0, 1000);
        car.Replaying = false;
        followCam.enabled = true;
        followCam.Snap();
        Current = State.Finished;
    }

    void PlayReplay(float dt)
    {
        playTime += dt;
        int i = (int)(playTime / Step);
        if (i + 1 >= take.frames.Count)
        {
            playTime = 0; i = 0;
            foreach (var t in car.skidTrails) t.Clear();
        }
        float k = playTime / Step - i;
        var a = take.frames[i];
        var b = take.frames[i + 1];
        car.transform.SetPositionAndRotation(Vector3.Lerp(a.p, b.p, k), Quaternion.Slerp(a.r, b.r, k));
        car.Pose(Mathf.Lerp(a.steer, b.steer, k), a.spin, a.slip, a.rpm);

        // Cut between a trackside camera, a low chase and a high orbit.
        shotTime -= dt;
        if (shotTime <= 0)
        {
            shot = (shot + 1) % 3;
            shotTime = 4.5f;
            var ahead = take.frames[Mathf.Min(take.frames.Count - 1, i + (int)(2f / Step))];
            trackside = ahead.p + ahead.r * new Vector3(7f, 0, 0) + Vector3.up * 1.4f;
        }
        var cam = followCam.transform;
        Vector3 p = car.transform.position;
        if (shot == 0) cam.position = trackside;
        else if (shot == 1) cam.position = p + car.transform.rotation * new Vector3(-3.5f, 0.7f, -4.5f);
        else cam.position = p + Quaternion.Euler(0, playTime * 25f, 0) * new Vector3(0, 6f, -10f);
        cam.LookAt(p + Vector3.up * 0.4f);
    }
}
