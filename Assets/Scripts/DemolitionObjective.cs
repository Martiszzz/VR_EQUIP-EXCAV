using UnityEngine;

// Namo dalys laikomos sugriautomis, kai pajuda / nuvirsta nuo pradinės vietos.
public class DemolitionObjective : Objective
{
    public Transform root;
    [Min(0.05f)] public float moveThreshold = 0.6f;  // m
    [Range(5f, 90f)] public float tiltThreshold = 40f;
    [Range(0.01f, 1f)] public float requiredFraction = 0.5f;
    [Min(0f)] public float settleDelay = 1.5f;       // kiek laukti po Begin, kol blokai nusės

    Rigidbody[] pieces;
    Vector3[] startPos;
    Quaternion[] startRot;
    float progress, clock, settleClock;
    bool began, baselineTaken, started;

    public override float Progress => progress;

    void Awake()
    {
        if (!root) root = transform;
        pieces = root.GetComponentsInChildren<Rigidbody>();
        startPos = new Vector3[pieces.Length];
        startRot = new Quaternion[pieces.Length];
    }

    public override void Begin()
    {
        began = true;
        baselineTaken = false;
        started = false;
        progress = 0;
        settleClock = settleDelay;
    }

    void Update()
    {
        if (!began || pieces.Length == 0) return;

        // Pradinė padėtis fiksuojama tik kai blokai nusėdo.
        if (!baselineTaken)
        {
            settleClock -= Time.deltaTime;
            if (settleClock > 0) return;
            for (int i = 0; i < pieces.Length; i++)
                if (pieces[i]) { startPos[i] = pieces[i].position; startRot[i] = pieces[i].rotation; }
            baselineTaken = true;
            clock = 0.25f;
            return;
        }

        clock -= Time.deltaTime;
        if (clock > 0) return;
        clock = 0.25f;

        int broken = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            var rb = pieces[i];
            if (!rb || (rb.position - startPos[i]).sqrMagnitude > moveThreshold * moveThreshold ||
                Quaternion.Angle(rb.rotation, startRot[i]) > tiltThreshold) broken++;
        }
        progress = Mathf.Clamp01(broken / (float)pieces.Length / requiredFraction);
        if (!started && broken > 0) { started = true; Raise("demolishing"); }
    }
}