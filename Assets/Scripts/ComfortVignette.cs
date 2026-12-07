using System.Collections.Generic;
using UnityEngine;

// VR comfort vignette. Darkens the view edges while the machine drives or slews.
// Spawns itself in any scene that contains a TrackDrive (so not in the menu).
public class ComfortVignette : MonoBehaviour
{
    public static bool VignetteEnabled = true;   // a future settings menu can toggle this

    [Header("Triggers")]
    [Min(0)] public float driveWeight = 0.6f;    // drive at full track speed adds this much
    [Min(1)] public float fullYawDegPerSecond = 25f;   // tracks turning
    [Min(1)] public float fullSlewDegPerSecond = 40f;  // cab slew

    [Header("Look")]
    [Range(0.15f, 0.9f)] public float tightestAperture = 0.24f; // smaller = stronger
    [Range(0.5f, 1f)] public float maxOpacity = 0.95f;
    [Min(0.01f)] public float tightenTime = 0.25f;
    [Min(0.05f)] public float relaxTime = 1.0f;
    [Min(0.1f)] public float distance = 0.3f;

    const float OpenAperture = 1.05f;   // inner edge is beyond the field of view
    TrackDrive drive;
    PartDriver[] slewDrivers;
    Transform holder;
    MeshRenderer meshRenderer;
    Material material;
    Mesh mesh;
    float strength, velocity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!FindAnyObjectByType<TrackDrive>()) return;
        if (FindAnyObjectByType<ComfortVignette>()) return;
        new GameObject("Comfort vignette").AddComponent<ComfortVignette>();
    }

    void Start()
    {
        drive = FindAnyObjectByType<TrackDrive>();
        var all = FindObjectsByType<PartDriver>(FindObjectsSortMode.None);
        var list = new List<PartDriver>();
        foreach (var d in all) if (d.useWorldAxis) list.Add(d);   // cab slew
        slewDrivers = list.ToArray();
        Build();
    }

    void Build()
    {
        mesh = new Mesh { name = "Vignette ring" };
        const int segments = 48;
        float[] radius = { 1.0f, 1.12f, 1.25f, 1.4f, 1.6f, 8f };
        float[] alpha = { 0f, 0.25f, 0.6f, 0.9f, 1f, 1f };
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        for (int ring = 0; ring < radius.Length; ring++)
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                vertices.Add(new Vector3(Mathf.Cos(a) * radius[ring], Mathf.Sin(a) * radius[ring], 0));
                colors.Add(new Color(0, 0, 0, alpha[ring]));
            }
        var triangles = new List<int>();
        for (int ring = 0; ring < radius.Length - 1; ring++)
            for (int i = 0; i < segments; i++)
            {
                int a = ring * segments + i, b = ring * segments + (i + 1) % segments;
                int c = a + segments, d = b + segments;
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);   // never culled

        var shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Unlit/Color");
        material = new Material(shader) { name = "Comfort vignette (runtime)", renderQueue = 4000 };

        var go = new GameObject("Vignette ring");
        go.transform.SetParent(transform, false);
        holder = go.transform;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = go.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;
    }

    float Demand()
    {
        float d = 0;
        if (drive && Ignition.EngineRunning)
        {
            float linear = Mathf.Abs(drive.LeftSpeed + drive.RightSpeed) * 0.5f / Mathf.Max(0.1f, drive.moveSpeed);
            float yaw = Mathf.Abs(drive.LeftSpeed - drive.RightSpeed) * 0.5f / Mathf.Max(0.05f, drive.trackHalfWidth) * Mathf.Rad2Deg;
            d += linear * driveWeight + yaw / fullYawDegPerSecond;
        }
        float slew = 0;
        if (slewDrivers != null)
            foreach (var s in slewDrivers) if (s && s.isActiveAndEnabled) slew = Mathf.Max(slew, Mathf.Abs(s.AngularVelocity));
        d += slew / fullSlewDegPerSecond;
        return Mathf.Clamp01(d);
    }

    void LateUpdate()
    {
        if (!holder) return;
        var cam = Camera.main;
        if (!cam) { meshRenderer.enabled = false; return; }
        if (transform.parent != cam.transform)
        {
            transform.SetParent(cam.transform, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        float target = VignetteEnabled ? Demand() : 0;
        float time = target > strength ? tightenTime : relaxTime;
        strength = Mathf.SmoothDamp(strength, target, ref velocity, time, Mathf.Infinity, Time.unscaledDeltaTime);

        bool visible = strength > 0.005f;
        meshRenderer.enabled = visible;
        if (!visible) return;

        // Smoothstep so light motion barely tints the edge and strong motion closes in.
        float eased = Mathf.SmoothStep(0, 1, strength);
        float aperture = Mathf.Lerp(OpenAperture, tightestAperture, eased);
        holder.localPosition = new Vector3(0, 0, distance);
        holder.localRotation = Quaternion.identity;
        holder.localScale = new Vector3(aperture, aperture, 1);
        material.color = new Color(0, 0, 0, maxOpacity);
    }

    void OnDestroy()
    {
        if (material) Dispose(material);
        if (mesh) Dispose(mesh);
    }
    static void Dispose(Object value) { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
}