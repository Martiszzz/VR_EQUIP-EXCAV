using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Decorative ground continues beyond the worksite; the original diggable surface
// and its heightmap remain unchanged. Also constrains the track footprint to it.
[ExecuteAlways, DefaultExecutionOrder(900)]
public class WorksiteSurroundings : MonoBehaviour
{
    public Terrain workTerrain;
    public Renderer workPlane;
    public TrackDrive drive;
    public Material groundMaterial;
    public Material markerMaterial;
    [Min(40)] public float extension = 180;
    [Min(0)] public float hillHeight = 32;
    [Min(0)] public float trackInset = 0.35f;
    [Range(16, 96)] public int segmentsPerSide = 64;
    [Range(8, 48)] public int rings = 32;

    GameObject generated;
    Mesh landscapeMesh, markerMesh;
    Material surfaceMaterial;
    Bounds site;
    bool ready, rebuildRequested;

    void OnEnable()
    {
        rebuildRequested = true;
        if (drive) drive.worksiteBounds = this;
    }
    void OnValidate() { rebuildRequested = true; }
    void Start() { Rebuild(); }
    void Update() { if (rebuildRequested) Rebuild(); }

    bool ReadSite()
    {
        if (workTerrain && workTerrain.terrainData)
        {
            var size = workTerrain.terrainData.size;
            site = new Bounds(workTerrain.transform.position + size * 0.5f, size);
        }
        else if (workPlane) site = workPlane.bounds;
        else return false;
        return site.size.x > 3 && site.size.z > 3;
    }

    float EdgeHeight(float x, float z)
    {
        if (!workTerrain || !workTerrain.terrainData) return site.max.y;
        var data = workTerrain.terrainData;
        return workTerrain.transform.position.y + data.GetInterpolatedHeight(
            Mathf.InverseLerp(site.min.x, site.max.x, x),
            Mathf.InverseLerp(site.min.z, site.max.z, z));
    }

    // Matching perimeter samples on every expanded ring keep the corners closed.
    Vector3 PerimeterPoint(int side, float t, float outward)
    {
        float x0 = site.min.x - outward, x1 = site.max.x + outward;
        float z0 = site.min.z - outward, z1 = site.max.z + outward;
        switch (side)
        {
            case 0: return new Vector3(Mathf.Lerp(x0, x1, t), 0, z0);
            case 1: return new Vector3(x1, 0, Mathf.Lerp(z0, z1, t));
            case 2: return new Vector3(Mathf.Lerp(x1, x0, t), 0, z1);
            default: return new Vector3(x0, 0, Mathf.Lerp(z1, z0, t));
        }
    }

    [ContextMenu("Rebuild surrounding landscape")]
    public void Rebuild()
    {
        rebuildRequested = false;
        ClearGenerated();
        ready = ReadSite();
        if (!ready || !groundMaterial) return;
        if (drive) drive.worksiteBounds = this;
        generated = new GameObject("Surrounding ground and distant hills");
        generated.hideFlags = HideFlags.DontSave;
        generated.transform.SetParent(transform, false);

        surfaceMaterial = new Material(groundMaterial) { hideFlags = HideFlags.DontSave };
        Vector2 tileSize = new Vector2(4, 4), tileOffset = Vector2.zero;
        if (workTerrain)
        {
            var data = workTerrain.terrainData;
            var layers = data.terrainLayers;
            // Sample the perimeter paint rather than assuming layer zero is grass.
            var weights = new float[layers.Length];
            for (int side = 0; side < 4; side++)
            for (int j = 0; j < 8 && layers.Length > 0; j++)
            {
                Vector3 p = PerimeterPoint(side, (j + 0.5f) / 8, 0);
                int x = Mathf.Clamp(Mathf.RoundToInt((p.x - site.min.x) / site.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
                int z = Mathf.Clamp(Mathf.RoundToInt((p.z - site.min.z) / site.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
                var paint = data.GetAlphamaps(x, z, 1, 1);
                for (int k = 0; k < weights.Length; k++) weights[k] += paint[0, 0, k];
            }
            int dominant = 0;
            for (int k = 1; k < weights.Length; k++) if (weights[k] > weights[dominant]) dominant = k;
            if (layers.Length > 0 && layers[dominant] && layers[dominant].diffuseTexture)
            {
                var layer = layers[dominant];
                surfaceMaterial.SetTexture("_BaseMap", layer.diffuseTexture);
                surfaceMaterial.SetColor("_BaseColor", Color.white);
                tileSize = layer.tileSize;
                tileOffset = layer.tileOffset;
            }
        }
        else if (workPlane.sharedMaterial && !workPlane.sharedMaterial.mainTexture)
        {
            // Keep the demolition yard extension close to the existing plane colour.
            var material = workPlane.sharedMaterial;
            if (material.HasProperty("_BaseColor")) surfaceMaterial.SetColor("_BaseColor", material.GetColor("_BaseColor"));
            else if (material.HasProperty("_Color")) surfaceMaterial.SetColor("_BaseColor", material.GetColor("_Color"));
        }

        int sideSegments = Mathf.Clamp(segmentsPerSide, 16, 96), ringCount = Mathf.Clamp(rings, 8, 48);
        int perimeter = sideSegments * 4;
        var vertices = new Vector3[(ringCount + 1) * perimeter];
        var uv = new Vector2[vertices.Length];
        var colors = new Color[vertices.Length];
        var indices = new int[ringCount * perimeter * 6];
        for (int ring = 0; ring <= ringCount; ring++)
        {
            float distance = Mathf.Max(40, extension) * Mathf.Pow((float)ring / ringCount, 1.55f);
            for (int p = 0; p < perimeter; p++)
            {
                // A tiny overlap covers rasterization cracks at the original edge.
                var point = PerimeterPoint(p / sideSegments, (float)(p % sideSegments) / sideSegments, ring == 0 ? -0.025f : distance);
                float edge = EdgeHeight(Mathf.Clamp(point.x, site.min.x, site.max.x), Mathf.Clamp(point.z, site.min.z, site.max.z));
                float rolling = Mathf.PerlinNoise(point.x * 0.024f + 91, point.z * 0.024f + 43);
                float ridge = 1 - Mathf.Abs(Mathf.PerlinNoise(point.x * 0.009f + 17, point.z * 0.009f + 71) * 2 - 1);
                float rise = Mathf.SmoothStep(0, 1, Mathf.Clamp01((distance - 4) / 65));
                point.y = edge + 0.003f + rise * Mathf.Max(0, hillHeight) * (0.18f + rolling * 0.35f + ridge * ridge * 0.65f);
                int index = ring * perimeter + p;
                float rockBlend = Mathf.SmoothStep(0, 1, Mathf.Clamp01((distance - 10) / 35));
                float variation = Mathf.Lerp(1, 0.92f + rolling * 0.16f, rockBlend);
                colors[index] = new Color(variation, variation, variation, rockBlend);
                vertices[index] = transform.InverseTransformPoint(point);
                uv[index] = new Vector2((point.x - site.min.x + tileOffset.x) / Mathf.Max(0.1f, tileSize.x),
                    (point.z - site.min.z + tileOffset.y) / Mathf.Max(0.1f, tileSize.y));
                if (ring == ringCount) continue;
                int next = ring * perimeter + (p + 1) % perimeter, outer = index + perimeter, outerNext = next + perimeter;
                int triangle = (ring * perimeter + p) * 6;
                indices[triangle] = index; indices[triangle + 1] = next; indices[triangle + 2] = outer;
                indices[triangle + 3] = next; indices[triangle + 4] = outerNext; indices[triangle + 5] = outer;
            }
        }
        landscapeMesh = new Mesh { name = "Continuous worksite landscape", hideFlags = HideFlags.DontSave };
        landscapeMesh.vertices = vertices; landscapeMesh.uv = uv; landscapeMesh.triangles = indices;
        landscapeMesh.colors = colors;
        landscapeMesh.RecalculateNormals(); landscapeMesh.RecalculateBounds();
        AddMesh("Landscape", landscapeMesh, surfaceMaterial);
        BuildMarkers();
    }

    void AddMesh(string meshName, Mesh mesh, Material material)
    {
        var child = new GameObject(meshName, typeof(MeshFilter), typeof(MeshRenderer));
        child.hideFlags = HideFlags.DontSave;
        child.transform.SetParent(generated.transform, false);
        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        // Scenery has no collider and cannot become diggable/support geometry.
    }

    void BuildMarkers()
    {
        if (!markerMaterial) return;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        int[] boxTriangles = { 0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4, 3,7,6, 3,6,2, 0,4,7, 0,7,3, 1,2,6, 1,6,5 };
        for (int side = 0; side < 4; side++)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt((side % 2 == 0 ? site.size.x : site.size.z) / 5), 2, 128);
            for (int i = 0; i < count; i++)
            {
                var p = PerimeterPoint(side, (float)i / count, -0.15f);
                p.y = EdgeHeight(p.x, p.z) + 0.32f;
                int start = vertices.Count;
                for (int j = 0; j < 8; j++)
                {
                    var offset = new Vector3((j == 1 || j == 2 || j == 5 || j == 6) ? 0.055f : -0.055f,
                        j >= 4 ? 0.32f : -0.32f, (j == 2 || j == 3 || j == 6 || j == 7) ? 0.055f : -0.055f);
                    vertices.Add(transform.InverseTransformPoint(p + offset));
                }
                for (int face = 0; face < boxTriangles.Length; face += 3)
                {
                    triangles.Add(start + boxTriangles[face]);
                    triangles.Add(start + boxTriangles[face + 2]);
                    triangles.Add(start + boxTriangles[face + 1]);
                }
            }
        }
        markerMesh = new Mesh { name = "Worksite boundary markers", hideFlags = HideFlags.DontSave };
        markerMesh.SetVertices(vertices); markerMesh.SetTriangles(triangles, 0);
        markerMesh.RecalculateNormals(); markerMesh.RecalculateBounds();
        AddMesh("Original worksite limits", markerMesh, markerMaterial);
    }

    public bool AllowsPose(Vector3 position, Quaternion rotation)
    {
        if (!ready || !drive || !drive.excavator) return true;
        var body = drive.excavator;
        var grounding = drive.grounding;
        int count = grounding && grounding.Ready ? 12 : 1;
        Quaternion delta = rotation * Quaternion.Inverse(body.rotation);
        for (int i = 0; i < count; i++)
        {
            var old = count == 1 ? body.position : grounding.SupportPoint(i);
            var proposed = position + delta * (old - body.position);
            if (OutsideDistance(proposed) > Mathf.Max(0.0001f, OutsideDistance(old))) return false;
        }
        return true;
    }

    float OutsideDistance(Vector3 p)
    {
        float x = Mathf.Max(0, Mathf.Max(site.min.x + trackInset - p.x, p.x - site.max.x + trackInset));
        float z = Mathf.Max(0, Mathf.Max(site.min.z + trackInset - p.z, p.z - site.max.z + trackInset));
        return x * x + z * z;
    }

    void FixedUpdate()
    {
        if (!Application.IsPlaying(gameObject) || !ready || !drive || !drive.excavator) return;
        var chassis = drive.excavator;
        var grounding = drive.grounding;
        var min = chassis.position; var max = min;
        if (grounding && grounding.Ready)
        {
            min = max = grounding.SupportPoint(0);
            for (int i = 1; i < 12; i++) { var p = grounding.SupportPoint(i); min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        }
        Vector3 correction = new Vector3(
            Mathf.Max(0, site.min.x + trackInset - min.x) + Mathf.Min(0, site.max.x - trackInset - max.x), 0,
            Mathf.Max(0, site.min.z + trackInset - min.z) + Mathf.Min(0, site.max.z - trackInset - max.z));
        if (correction.sqrMagnitude < 0.00000001f) return;
        // Hydraulic reaction forces can also push the chassis; keep those inside
        // without changing vertical suspension, arm movement or adding a spring.
        var body = chassis.GetComponent<Rigidbody>();
        if (body)
        {
            body.position += correction;
            if (!body.isKinematic)
            {
                var velocity = body.linearVelocity;
                if (velocity.x * correction.x < 0) velocity.x = 0;
                if (velocity.z * correction.z < 0) velocity.z = 0;
                body.linearVelocity = velocity;
            }
        }
        else chassis.position += correction;
        if (grounding) grounding.RefreshState();
    }

    void OnDisable()
    {
        if (drive && drive.worksiteBounds == this) drive.worksiteBounds = null;
        ClearGenerated();
        ready = false;
    }
    void ClearGenerated()
    {
        Release(generated); Release(landscapeMesh); Release(markerMesh); Release(surfaceMaterial);
        generated = null; landscapeMesh = markerMesh = null; surfaceMaterial = null;
    }
    static void Release(Object item)
    {
        if (!item) return;
        if (Application.isPlaying) Destroy(item); else DestroyImmediate(item);
    }
}
