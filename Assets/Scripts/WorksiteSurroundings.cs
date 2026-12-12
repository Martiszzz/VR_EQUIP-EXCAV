using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Decorative ground and low-poly natural scenery continue beyond the worksite;
// the original diggable surface and its heightmap remain unchanged.
// Also constrains the track footprint to the worksite bounds.
[ExecuteAlways, DefaultExecutionOrder(900)]
public class WorksiteSurroundings : MonoBehaviour
{
    public Terrain workTerrain;
    public Renderer workPlane;
    public TrackDrive drive;
    public Material groundMaterial;
    public Material markerMaterial;
    public Material sceneryMaterial;
    [Min(40)] public float extension = 180;
    [Min(0)] public float hillHeight = 32;
    [Min(0)] public float trackInset = 0.35f;
    [Range(16, 96)] public int segmentsPerSide = 64;
    [Range(8, 48)] public int rings = 32;

    [Header("Surrounding Scenery")]
    public bool generateScenery = true;
    public bool generateInnerYardDetails = true;
    public bool perimeterFenceRails = true;
    [Range(0, 160)] public int treeCount = 96;
    [Range(0, 100)] public int rockCount = 52;
    [Range(0, 100)] public int bushCount = 48;
    [Range(0, 140)] public int grassTuftCount = 72;

    GameObject generated;
    Mesh landscapeMesh, markerMesh, sceneryMesh;
    Material surfaceMaterial, runtimeSceneryMaterial;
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

    float LandscapeHeight(float x, float z, float outward)
    {
        float edge = EdgeHeight(Mathf.Clamp(x, site.min.x, site.max.x), Mathf.Clamp(z, site.min.z, site.max.z));
        float rolling = Mathf.PerlinNoise(x * 0.024f + 91f, z * 0.024f + 43f);
        float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.009f + 17f, z * 0.009f + 71f) * 2f - 1f);
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((outward - 4f) / 65f));
        return edge + 0.003f + rise * Mathf.Max(0f, hillHeight) * (0.18f + rolling * 0.35f + ridge * ridge * 0.65f);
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

    Material ResolveSceneryMaterial()
    {
        if (sceneryMaterial) return sceneryMaterial;
        if (!runtimeSceneryMaterial)
        {
            var shader = Shader.Find("Excavator/Worksite Scenery")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? (groundMaterial ? groundMaterial.shader : Shader.Find("Standard"));
            if (shader)
                runtimeSceneryMaterial = new Material(shader) { name = "Worksite Scenery (Runtime)", hideFlags = HideFlags.DontSave };
        }
        return runtimeSceneryMaterial;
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
                float rolling = Mathf.PerlinNoise(point.x * 0.024f + 91f, point.z * 0.024f + 43f);
                float edgeWarp = (Mathf.PerlinNoise(point.x * 0.09f + 19f, point.z * 0.09f + 67f) - 0.5f) * 3.6f;
                float meadowPatch = Mathf.PerlinNoise(point.x * 0.045f + 53f, point.z * 0.045f + 11f);
                float d = ring == 0 ? 0f : distance;
                point.y = LandscapeHeight(point.x, point.z, d);
                int index = ring * perimeter + p;
                float grassBlend = ring == 0 ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d + edgeWarp - 0.8f) / 7.5f));
                float rockBlend = ring == 0 ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 16f) / 48f));
                float variation01 = ring == 0 ? 0.5f : Mathf.Clamp01(0.35f + rolling * 0.45f);
                colors[index] = new Color(grassBlend, rockBlend, meadowPatch, variation01);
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
        if (generateScenery) BuildScenery();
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
        var fenceMat = ResolveSceneryMaterial() ?? markerMaterial;
        if (!fenceMat) return;

        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();

        Color steelDark = new Color(0.20f, 0.23f, 0.25f);
        Color steelMid = new Color(0.29f, 0.32f, 0.34f);
        Color safetyAmber = new Color(0.86f, 0.54f, 0.14f);
        Color railAmber = new Color(0.76f, 0.49f, 0.16f);
        Color signYellow = new Color(0.88f, 0.68f, 0.14f);

        var postBases = new List<Vector3>();
        var postIsCorner = new List<bool>();
        var postSide = new List<int>();
        var postSideIndex = new List<int>();
        var sidePostCounts = new int[4];

        for (int side = 0; side < 4; side++)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt((side % 2 == 0 ? site.size.x : site.size.z) / 5f), 2, 128);
            sidePostCounts[side] = count;
            for (int i = 0; i < count; i++)
            {
                var p = PerimeterPoint(side, (float)i / count, -0.15f);
                p.y = EdgeHeight(p.x, p.z);
                postBases.Add(p);
                postIsCorner.Add(i == 0);
                postSide.Add(side);
                postSideIndex.Add(i);
            }
        }

        for (int i = 0; i < postBases.Count; i++)
        {
            Vector3 p = postBases[i];
            bool corner = postIsCorner[i];
            float w = corner ? 0.13f : 0.095f;
            float h = corner ? 1.02f : 0.90f;

            // Ground collar
            AddBox(verts, cols, tris, p + Vector3.up * 0.04f, Quaternion.identity,
                new Vector3(w * 1.45f, 0.08f, w * 1.45f), steelDark);
            // Main post body
            AddBox(verts, cols, tris, p + Vector3.up * (h * 0.46f), Quaternion.identity,
                new Vector3(w, h * 0.86f, w), steelMid);
            // High-visibility amber safety cap
            AddBox(verts, cols, tris, p + Vector3.up * (h - 0.075f), Quaternion.identity,
                new Vector3(w * 1.08f, 0.15f, w * 1.08f), safetyAmber);

            if (perimeterFenceRails)
            {
                Vector3 next = postBases[(i + 1) % postBases.Count];
                AddBeam(verts, cols, tris, p + Vector3.up * 0.72f, next + Vector3.up * 0.72f, 0.042f, 0.068f, railAmber);
                AddBeam(verts, cols, tris, p + Vector3.up * 0.36f, next + Vector3.up * 0.36f, 0.036f, 0.048f, steelDark);
            }

            // Mount bold inward-facing worksite warning signs on 2 posts per side
            int side = postSide[i];
            int countOnSide = sidePostCounts[side];
            int signIdxA = Mathf.Max(1, countOnSide / 3);
            int signIdxB = Mathf.Max(signIdxA + 1, (countOnSide * 2) / 3);
            if (generateInnerYardDetails && (postSideIndex[i] == signIdxA || (countOnSide >= 5 && postSideIndex[i] == signIdxB)))
            {
                Quaternion signRot = SideInwardRotation(side);
                Vector3 inward = signRot * Vector3.forward;
                Vector3 signCenter = p + Vector3.up * 0.60f + inward * (w * 0.5f + 0.022f);
                AddBox(verts, cols, tris, signCenter, signRot, new Vector3(0.84f, 0.52f, 0.028f), steelDark);
                AddBox(verts, cols, tris, signCenter + inward * 0.010f, signRot, new Vector3(0.76f, 0.44f, 0.018f), signYellow);
                AddBox(verts, cols, tris, signCenter + inward * 0.018f + Vector3.up * 0.07f, signRot, new Vector3(0.52f, 0.065f, 0.010f), steelDark);
                AddBox(verts, cols, tris, signCenter + inward * 0.018f - Vector3.up * 0.06f, signRot, new Vector3(0.36f, 0.050f, 0.010f), steelDark);
            }
        }

        markerMesh = new Mesh
        {
            name = "Worksite perimeter fence",
            hideFlags = HideFlags.DontSave,
            indexFormat = IndexFormat.UInt32
        };
        markerMesh.SetVertices(verts);
        markerMesh.SetColors(cols);
        markerMesh.SetTriangles(tris, 0);
        markerMesh.RecalculateNormals();
        markerMesh.RecalculateBounds();
        AddMesh("Original worksite limits", markerMesh, fenceMat);
    }

    // ── Procedural surrounding scenery (trees, boulders, bushes, grass) ────
    void BuildScenery()
    {
        var mat = ResolveSceneryMaterial();
        if (!mat) return;

        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();

        int seed = 1337 ^ (gameObject.scene.name != null ? gameObject.scene.name.GetHashCode() : 0)
            ^ Mathf.RoundToInt(site.center.x * 17f + site.center.z * 31f);
        var rng = new System.Random(seed);

        float maxRange = Mathf.Min(Mathf.Max(36f, extension * 0.45f), 66f);
        var placedTrees = new List<Vector2>(treeCount);
        var placedRocks = new List<Vector2>(rockCount);

        // 1. Conifer / pine tree line outside the worksite perimeter
        int treeAttempts = treeCount * 5;
        for (int a = 0; a < treeAttempts && placedTrees.Count < treeCount; a++)
        {
            int side = a % 4;
            float t = NextRange(rng, 0.02f, 0.98f);
            // Bias slightly closer so trees frame the misty horizon clearly inside fog
            float u = NextFloat(rng);
            float outward = Mathf.Lerp(4.2f, maxRange, u * u * 0.65f + u * 0.35f);
            Vector3 p = PerimeterPoint(side, t, outward);

            // Natural grove clustering with small scenic clearings
            float grove = Mathf.PerlinNoise(p.x * 0.055f + 13.7f, p.z * 0.055f + 29.1f);
            if (grove < 0.24f && NextFloat(rng) < 0.75f) continue;

            var p2 = new Vector2(p.x, p.z);
            float minDist = Mathf.Lerp(3.3f, 5.2f, u);
            if (IsTooClose(placedTrees, p2, minDist)) continue;
            placedTrees.Add(p2);

            p.y = LandscapeHeight(p.x, p.z, outward) - 0.35f;
            float height = Mathf.Lerp(4.8f, 9.2f, NextFloat(rng)) * Mathf.Lerp(0.88f, 1.22f, u);
            float radius = height * NextRange(rng, 0.22f, 0.30f);
            float hueShift = NextRange(rng, -0.04f, 0.04f);
            float shade = NextRange(rng, 0.86f, 1.14f);
            Color foliageBase = new Color(
                Mathf.Clamp01((0.16f + hueShift * 0.5f) * shade),
                Mathf.Clamp01((0.26f + hueShift) * shade),
                Mathf.Clamp01((0.17f - hueShift * 0.4f) * shade));
            Quaternion tilt = Quaternion.Euler(NextRange(rng, -3.5f, 3.5f), NextRange(rng, 0f, 360f), NextRange(rng, -3.5f, 3.5f));
            AddConifer(verts, cols, tris, p, tilt, height, radius, foliageBase, rng);
        }

        // 2. Weathered boulders & rock outcrops
        int rockAttempts = rockCount * 4;
        for (int a = 0; a < rockAttempts && placedRocks.Count < rockCount; a++)
        {
            int side = a % 4;
            float t = NextRange(rng, 0.01f, 0.99f);
            float u = NextFloat(rng);
            float outward = Mathf.Lerp(1.6f, Mathf.Min(36f, maxRange), u * u * 0.55f + u * 0.45f);
            Vector3 p = PerimeterPoint(side, t, outward);
            var p2 = new Vector2(p.x, p.z);
            if (IsTooClose(placedRocks, p2, 2.2f)) continue;
            placedRocks.Add(p2);

            float scale = NextRange(rng, 0.55f, 1.85f) * Mathf.Lerp(0.85f, 1.35f, u);
            p.y = LandscapeHeight(p.x, p.z, outward) - scale * 0.28f;
            float tone = NextRange(rng, 0.33f, 0.46f);
            Color rockCol = new Color(tone * 1.03f, tone * 1.01f, tone * 0.96f);
            AddRock(verts, cols, tris, p, scale, rockCol, rng);

            // Occasional smaller companion boulder to form an outcrop
            if (NextFloat(rng) < 0.45f)
            {
                float ang = NextRange(rng, 0f, Mathf.PI * 2f);
                float dist = scale * NextRange(rng, 0.75f, 1.25f);
                float cx = p.x + Mathf.Cos(ang) * dist;
                float cz = p.z + Mathf.Sin(ang) * dist;
                float cOut = Mathf.Max(Mathf.Max(site.min.x - cx, cx - site.max.x), Mathf.Max(site.min.z - cz, cz - site.max.z));
                if (cOut > 1.2f)
                {
                    float cScale = scale * NextRange(rng, 0.42f, 0.68f);
                    Vector3 cp = new Vector3(cx, LandscapeHeight(cx, cz, cOut) - cScale * 0.28f, cz);
                    AddRock(verts, cols, tris, cp, cScale, rockCol * 0.92f, rng);
                }
            }
        }

        // 3. Low shrubs & bushes along the outer fence line and clearings
        for (int i = 0; i < bushCount; i++)
        {
            int side = i % 4;
            float t = NextRange(rng, 0.01f, 0.99f);
            float u = NextFloat(rng);
            float outward = Mathf.Lerp(0.9f, 20f, u * u);
            Vector3 p = PerimeterPoint(side, t, outward);
            p.y = LandscapeHeight(p.x, p.z, outward) - 0.08f;

            float radius = NextRange(rng, 0.42f, 0.95f);
            float shade = NextRange(rng, 0.85f, 1.15f);
            Color bushCol = new Color(0.21f * shade, 0.30f * shade, 0.17f * shade);
            AddBush(verts, cols, tris, p, radius, bushCol, rng);
        }

        // 4. Grass tufts right outside the perimeter fence to soften the seam
        for (int i = 0; i < grassTuftCount; i++)
        {
            int side = i % 4;
            float t = NextRange(rng, 0.01f, 0.99f);
            float outward = Mathf.Lerp(0.45f, 9.5f, NextFloat(rng) * NextFloat(rng));
            Vector3 p = PerimeterPoint(side, t, outward);
            p.y = LandscapeHeight(p.x, p.z, outward) - 0.04f;

            float h = NextRange(rng, 0.26f, 0.56f);
            float dry = NextFloat(rng);
            Color baseCol = Color.Lerp(new Color(0.22f, 0.28f, 0.15f), new Color(0.32f, 0.31f, 0.18f), dry);
            Color tipCol = Color.Lerp(new Color(0.31f, 0.38f, 0.20f), new Color(0.46f, 0.42f, 0.24f), dry);
            AddGrassTuft(verts, cols, tris, p, h, baseCol, tipCol, rng);
        }

        // 5. Subtle inside-fence worksite details (strictly along clear inner edges)
        if (generateInnerYardDetails)
            BuildInnerYardDetails(verts, cols, tris, rng);

        if (verts.Count == 0) return;

        sceneryMesh = new Mesh
        {
            name = "Surrounding worksite scenery",
            hideFlags = HideFlags.DontSave,
            indexFormat = IndexFormat.UInt32
        };
        sceneryMesh.SetVertices(verts);
        sceneryMesh.SetColors(cols);
        sceneryMesh.SetTriangles(tris, 0);
        sceneryMesh.RecalculateNormals();
        sceneryMesh.RecalculateBounds();
        AddMesh("Surrounding trees and rocks", sceneryMesh, mat);
    }

    // ── Visible inner worksite details (zero colliders, obstacle-aware) ────
    void BuildInnerYardDetails(List<Vector3> verts, List<Color> cols, List<int> tris, System.Random rng)
    {
        var keepOut = CollectInnerKeepOutRects();
        var placedProps = new List<Vector2>();

        // 1. Natural verge shrubs, grass tufts & stones creeping inside the fence line
        for (int i = 0; i < 28; i++)
        {
            int side = i % 4;
            float t = NextRange(rng, 0.02f, 0.98f);
            float inset = NextRange(rng, 0.25f, 1.35f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            if (IsBlocked(keepOut, p.x, p.z, 0.75f)) continue;
            p.y = EdgeHeight(p.x, p.z) - 0.06f;

            float radius = NextRange(rng, 0.42f, 0.85f);
            float shade = NextRange(rng, 0.86f, 1.14f);
            Color bushCol = new Color(0.21f * shade, 0.31f * shade, 0.16f * shade);
            AddBush(verts, cols, tris, p, radius, bushCol, rng);
        }

        for (int i = 0; i < 76; i++)
        {
            int side = i % 4;
            float t = NextRange(rng, 0.01f, 0.99f);
            float inset = NextRange(rng, 0.22f, 1.45f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            if (IsBlocked(keepOut, p.x, p.z, 0.45f)) continue;
            p.y = EdgeHeight(p.x, p.z) - 0.02f;

            float h = NextRange(rng, 0.26f, 0.56f);
            float dry = NextFloat(rng);
            Color baseCol = Color.Lerp(new Color(0.21f, 0.29f, 0.14f), new Color(0.32f, 0.31f, 0.17f), dry);
            Color tipCol = Color.Lerp(new Color(0.31f, 0.41f, 0.19f), new Color(0.46f, 0.42f, 0.22f), dry);
            AddGrassTuft(verts, cols, tris, p, h, baseCol, tipCol, rng);
        }

        for (int i = 0; i < 32; i++)
        {
            int side = i % 4;
            float t = NextRange(rng, 0.02f, 0.98f);
            float inset = NextRange(rng, 0.30f, 1.65f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            if (IsBlocked(keepOut, p.x, p.z, 0.50f)) continue;

            float scale = NextRange(rng, 0.14f, 0.34f);
            p.y = EdgeHeight(p.x, p.z) - scale * 0.28f;
            float tone = NextRange(rng, 0.35f, 0.49f);
            AddRock(verts, cols, tris, p, scale, new Color(tone * 1.02f, tone, tone * 0.95f), rng);
        }

        // 2. Worksite floodlight towers near clear inner corners (up to 3, very visible from cab)
        int towersPlaced = 0;
        for (int corner = 0; corner < 4 && towersPlaced < 3; corner++)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float t = attempt < 4 ? NextRange(rng, 0.05f, 0.18f) : NextRange(rng, 0.82f, 0.95f);
                float inset = NextRange(rng, 1.5f, 2.8f);
                Vector3 p = PerimeterPoint(corner, t, -inset);
                var p2 = new Vector2(p.x, p.z);
                if (IsBlocked(keepOut, p.x, p.z, 1.4f) || IsTooClose(placedProps, p2, 8.0f)) continue;

                p.y = EdgeHeight(p.x, p.z);
                Vector3 toCenter = new Vector3(site.center.x - p.x, 0f, site.center.z - p.z);
                Quaternion rot = toCenter.sqrMagnitude > 0.1f ? Quaternion.LookRotation(toCenter.normalized, Vector3.up) : SideInwardRotation(corner);
                AddLightTower(verts, cols, tris, p, rot);
                placedProps.Add(p2);
                towersPlaced++;
                break;
            }
        }

        // 3. Stacked concrete drainage culvert pipes (up to 3 stacks)
        int culvertsPlaced = 0;
        for (int attempt = 0; attempt < 48 && culvertsPlaced < 3; attempt++)
        {
            int side = attempt % 4;
            float t = NextRange(rng, 0.14f, 0.86f);
            float inset = NextRange(rng, 1.7f, 3.4f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            var p2 = new Vector2(p.x, p.z);
            if (IsBlocked(keepOut, p.x, p.z, 1.6f) || IsTooClose(placedProps, p2, 6.0f)) continue;

            p.y = EdgeHeight(p.x, p.z);
            Quaternion rot = SideInwardRotation(side) * Quaternion.Euler(0f, NextRange(rng, -15f, 15f), 0f);
            AddCulvertPipeStack(verts, cols, tris, p, rot);
            placedProps.Add(p2);
            culvertsPlaced++;
        }

        // 4. Industrial wooden cable reels / spools (up to 3)
        int reelsPlaced = 0;
        for (int attempt = 0; attempt < 48 && reelsPlaced < 3; attempt++)
        {
            int side = (attempt + 1) % 4;
            float t = NextRange(rng, 0.12f, 0.88f);
            float inset = NextRange(rng, 1.5f, 3.2f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            var p2 = new Vector2(p.x, p.z);
            if (IsBlocked(keepOut, p.x, p.z, 1.35f) || IsTooClose(placedProps, p2, 5.0f)) continue;

            p.y = EdgeHeight(p.x, p.z);
            Quaternion rot = SideInwardRotation(side) * Quaternion.Euler(0f, NextRange(rng, -35f, 35f), 0f);
            AddCableReel(verts, cols, tris, p, rot, rng);
            placedProps.Add(p2);
            reelsPlaced++;
        }

        // 5. High-vis orange/white striped construction barricades (up to 5)
        int barricadesPlaced = 0;
        for (int attempt = 0; attempt < 56 && barricadesPlaced < 5; attempt++)
        {
            int side = attempt % 4;
            float t = NextRange(rng, 0.10f, 0.90f);
            float inset = NextRange(rng, 1.3f, 2.8f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            var p2 = new Vector2(p.x, p.z);
            if (IsBlocked(keepOut, p.x, p.z, 1.35f) || IsTooClose(placedProps, p2, 4.8f)) continue;

            p.y = EdgeHeight(p.x, p.z);
            Quaternion rot = SideInwardRotation(side) * Quaternion.Euler(0f, NextRange(rng, -12f, 12f), 0f);
            AddConstructionBarricade(verts, cols, tris, p, rot);
            placedProps.Add(p2);
            barricadesPlaced++;
        }

        // 6. Concrete jersey safety barriers along clear fence stretches (up to 4)
        int barriersPlaced = 0;
        for (int side = 0; side < 4 && barriersPlaced < 4; side++)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                float t = NextRange(rng, 0.12f, 0.88f);
                float inset = NextRange(rng, 1.15f, 2.4f);
                Vector3 p = PerimeterPoint(side, t, -inset);
                var p2 = new Vector2(p.x, p.z);
                if (IsBlocked(keepOut, p.x, p.z, 1.45f) || IsTooClose(placedProps, p2, 4.8f)) continue;

                p.y = EdgeHeight(p.x, p.z);
                Quaternion rot = SideInwardRotation(side) * Quaternion.Euler(0f, NextRange(rng, -6f, 6f), 0f);
                AddJerseyBarrier(verts, cols, tris, p, rot);
                placedProps.Add(p2);
                barriersPlaced++;
                break;
            }
        }

        // 7. Stacked wooden pallet & timber cribbing bundles (up to 3)
        int palletsPlaced = 0;
        for (int attempt = 0; attempt < 48 && palletsPlaced < 3; attempt++)
        {
            int side = (attempt + 2) % 4;
            float t = NextRange(rng, 0.10f, 0.90f);
            float inset = NextRange(rng, 1.4f, 3.0f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            var p2 = new Vector2(p.x, p.z);
            if (IsBlocked(keepOut, p.x, p.z, 1.45f) || IsTooClose(placedProps, p2, 5.2f)) continue;

            p.y = EdgeHeight(p.x, p.z);
            Quaternion rot = SideInwardRotation(side) * Quaternion.Euler(0f, NextRange(rng, -14f, 14f), 0f);
            AddTimberPallet(verts, cols, tris, p, rot, rng);
            placedProps.Add(p2);
            palletsPlaced++;
        }

        // 8. Aggregate / gravel staging mounds tucked near clear inner edges (up to 3)
        int moundsPlaced = 0;
        for (int attempt = 0; attempt < 48 && moundsPlaced < 3; attempt++)
        {
            int side = (attempt + 3) % 4;
            float t = NextRange(rng, 0.08f, 0.92f);
            float inset = NextRange(rng, 1.6f, 3.2f);
            Vector3 p = PerimeterPoint(side, t, -inset);
            var p2 = new Vector2(p.x, p.z);
            if (IsBlocked(keepOut, p.x, p.z, 1.75f) || IsTooClose(placedProps, p2, 6.0f)) continue;

            p.y = EdgeHeight(p.x, p.z);
            float radius = NextRange(rng, 1.35f, 1.85f);
            float height = NextRange(rng, 0.62f, 0.92f);
            AddGravelMound(verts, cols, tris, p, radius, height, rng);
            placedProps.Add(p2);
            moundsPlaced++;
        }
    }

    List<Rect> CollectInnerKeepOutRects()
    {
        var rects = new List<Rect>();
        var renderers = FindObjectsByType<Renderer>();
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (!r || r == workPlane) continue;
            if (r.gameObject.layer == 5) continue; // ignore UI
            if (generated && r.transform.IsChildOf(generated.transform)) continue;
            if (r.transform.IsChildOf(transform)) continue;
            var b = r.bounds;
            // Ignore huge ground/terrain meshes and tiny decorative/UI bits
            if (b.size.x > 18f || b.size.z > 18f) continue;
            if (b.size.x < 0.08f && b.size.z < 0.08f) continue;
            rects.Add(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
        }

        if (drive && drive.excavator)
        {
            var ep = drive.excavator.position;
            rects.Add(Rect.MinMaxRect(ep.x - 4.8f, ep.z - 4.8f, ep.x + 4.8f, ep.z + 4.8f));
        }

        var pits = FindObjectsByType<DigPitObjective>();
        for (int i = 0; i < pits.Length; i++)
        {
            if (!pits[i]) continue;
            var pz = pits[i].zone ? pits[i].zone.position : pits[i].transform.position;
            float r = Mathf.Max(pits[i].size.x, pits[i].size.y) * 0.5f + 2.8f;
            rects.Add(Rect.MinMaxRect(pz.x - r, pz.z - r, pz.x + r, pz.z + r));
        }
        return rects;
    }

    static bool IsBlocked(List<Rect> keepOut, float x, float z, float padding)
    {
        for (int i = 0; i < keepOut.Count; i++)
        {
            var r = keepOut[i];
            if (x >= r.xMin - padding && x <= r.xMax + padding && z >= r.yMin - padding && z <= r.yMax + padding)
                return true;
        }
        return false;
    }

    static Quaternion SideInwardRotation(int side)
    {
        switch (side)
        {
            case 0: return Quaternion.identity;                // min Z -> face +Z
            case 1: return Quaternion.Euler(0f, -90f, 0f);     // max X -> face -X
            case 2: return Quaternion.Euler(0f, 180f, 0f);     // max Z -> face -Z
            default: return Quaternion.Euler(0f, 90f, 0f);     // min X -> face +X
        }
    }

    void AddLightTower(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 groundPos, Quaternion rot)
    {
        Color concrete = new Color(0.48f, 0.49f, 0.47f);
        Color steel = new Color(0.32f, 0.35f, 0.37f);
        Color housing = new Color(0.16f, 0.19f, 0.21f);
        Color amber = new Color(0.88f, 0.56f, 0.14f);
        Color lampLens = new Color(0.96f, 0.94f, 0.84f);

        // Concrete ballast block + amber corner band
        AddBox(verts, cols, tris, groundPos + Vector3.up * 0.32f, rot, new Vector3(0.84f, 0.64f, 0.84f), concrete);
        AddBox(verts, cols, tris, groundPos + Vector3.up * 0.56f, rot, new Vector3(0.87f, 0.10f, 0.87f), amber);

        // Tapered steel mast
        AddFrustum(verts, cols, tris, groundPos, rot, 0.62f, 5.15f, 0.11f, 0.065f, 6, steel * 0.88f, steel * 1.08f, false);

        // Top crossbar & twin angled floodlight heads aimed into the worksite
        AddBox(verts, cols, tris, groundPos + Vector3.up * 5.12f, rot, new Vector3(1.15f, 0.08f, 0.09f), housing);
        Quaternion lampTilt = rot * Quaternion.Euler(26f, 0f, 0f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 lampCenter = groundPos + rot * new Vector3(side * 0.42f, 5.20f, 0.08f);
            AddBox(verts, cols, tris, lampCenter, lampTilt, new Vector3(0.36f, 0.24f, 0.18f), housing);
            AddBox(verts, cols, tris, lampCenter + lampTilt * new Vector3(0f, 0f, 0.095f), lampTilt,
                new Vector3(0.30f, 0.18f, 0.025f), lampLens);
        }
    }

    void AddCulvertPipeStack(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 groundPos, Quaternion rot)
    {
        Color pipeOuter = new Color(0.55f, 0.56f, 0.53f);
        Color pipeShade = new Color(0.46f, 0.47f, 0.45f);
        Color pipeHollow = new Color(0.14f, 0.15f, 0.16f);
        Color chockWood = new Color(0.36f, 0.26f, 0.16f);

        float r = 0.42f;
        float len = 2.35f;

        // Wooden sleeper chocks under bottom pipes
        for (int z = -1; z <= 1; z += 2)
            AddBox(verts, cols, tris, groundPos + rot * new Vector3(0f, 0.06f, z * 0.72f), rot,
                new Vector3(2.05f, 0.12f, 0.14f), chockWood);

        // 3 concrete culvert pipes (2 bottom + 1 top) lying horizontally along local Z
        Quaternion pipeRot = rot * Quaternion.Euler(90f, 0f, 0f);
        Vector3[] offsets =
        {
            new Vector3(-r * 1.06f, 0.12f + r, 0f),
            new Vector3( r * 1.06f, 0.12f + r, 0f),
            new Vector3(0f, 0.12f + r + r * 1.76f, 0f)
        };
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 c = groundPos + rot * offsets[i];
            AddFrustum(verts, cols, tris, c, pipeRot, -len * 0.5f, len * 0.5f, r, r, 10, pipeShade, pipeOuter, false);
            // Draw rim + dark hollow opening on both ends
            AddPipeEnd(verts, cols, tris, c, pipeRot, len * 0.5f, r, r * 0.74f, pipeOuter, pipeHollow, true);
            AddPipeEnd(verts, cols, tris, c, pipeRot, -len * 0.5f, r, r * 0.74f, pipeShade, pipeHollow, false);
        }
    }

    void AddPipeEnd(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 origin, Quaternion rot, float y, float outerR, float innerR, Color rimCol, Color holeCol, bool faceUp)
    {
        int sides = 10;
        Vector3 normalDir = rot * (faceUp ? Vector3.up : Vector3.down);
        Vector3 center = origin + rot * new Vector3(0f, y + (faceUp ? 0.004f : -0.004f), 0f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides;
            float a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 o0 = origin + rot * new Vector3(Mathf.Cos(a0) * outerR, y, Mathf.Sin(a0) * outerR);
            Vector3 o1 = origin + rot * new Vector3(Mathf.Cos(a1) * outerR, y, Mathf.Sin(a1) * outerR);
            Vector3 i0 = origin + rot * new Vector3(Mathf.Cos(a0) * innerR, y + (faceUp ? 0.004f : -0.004f), Mathf.Sin(a0) * innerR);
            Vector3 i1 = origin + rot * new Vector3(Mathf.Cos(a1) * innerR, y + (faceUp ? 0.004f : -0.004f), Mathf.Sin(a1) * innerR);
            AddQuadOutward(verts, cols, tris, o0, o1, i1, i0, rimCol, rimCol, rimCol, rimCol, normalDir);
            AddTriOutward(verts, cols, tris, center, i0, i1, holeCol, holeCol, holeCol, normalDir);
        }
    }

    void AddCableReel(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 groundPos, Quaternion rot, System.Random rng)
    {
        Color wood = new Color(0.50f, 0.38f, 0.23f);
        Color woodDark = new Color(0.39f, 0.29f, 0.17f);
        Color hubSteel = new Color(0.22f, 0.24f, 0.26f);
        Color cableCol = NextFloat(rng) < 0.5f ? new Color(0.82f, 0.42f, 0.12f) : new Color(0.16f, 0.18f, 0.20f);

        float flangeR = 0.62f;
        float cableR = 0.46f;
        float halfW = 0.38f;
        Vector3 center = groundPos + Vector3.up * flangeR;
        Quaternion drumRot = rot * Quaternion.Euler(0f, 0f, 90f); // cylinder axis along local X

        // Coiled cable core
        AddFrustum(verts, cols, tris, center, drumRot, -halfW + 0.06f, halfW - 0.06f, cableR, cableR, 12, cableCol * 0.9f, cableCol, false);

        // Left and right wooden flange wheels
        for (int side = -1; side <= 1; side += 2)
        {
            float y0 = side < 0 ? -halfW : halfW - 0.07f;
            float y1 = y0 + 0.07f;
            AddFrustum(verts, cols, tris, center, drumRot, y0, y1, flangeR, flangeR, 12, woodDark, wood, false);
            AddPipeEnd(verts, cols, tris, center, drumRot, side > 0 ? y1 : y0, flangeR, 0.14f, wood, hubSteel, side > 0);
            AddPipeEnd(verts, cols, tris, center, drumRot, side > 0 ? y0 : y1, flangeR, cableR * 0.95f, woodDark, woodDark, side < 0);
        }
    }

    void AddConstructionBarricade(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 groundPos, Quaternion rot)
    {
        Color legSteel = new Color(0.24f, 0.27f, 0.29f);
        Color orange = new Color(0.90f, 0.40f, 0.10f);
        Color white = new Color(0.88f, 0.89f, 0.86f);

        // Two A-frame steel legs at left and right ends
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 0.78f;
            AddBeam(verts, cols, tris, groundPos + rot * new Vector3(x, 0f, -0.34f),
                groundPos + rot * new Vector3(x, 1.04f, 0f), 0.055f, 0.055f, legSteel);
            AddBeam(verts, cols, tris, groundPos + rot * new Vector3(x, 0f, 0.34f),
                groundPos + rot * new Vector3(x, 1.04f, 0f), 0.055f, 0.055f, legSteel);
        }

        // Upper & lower orange-and-white striped barricade boards
        float[] boardHeights = { 0.86f, 0.50f };
        for (int b = 0; b < boardHeights.Length; b++)
        {
            float y = boardHeights[b];
            for (int s = -3; s <= 3; s++)
            {
                Color stripe = ((s + b) & 1) == 0 ? orange : white;
                AddBox(verts, cols, tris, groundPos + rot * new Vector3(s * 0.26f, y, 0f), rot,
                    new Vector3(0.26f, 0.22f, 0.055f), stripe);
            }
        }
    }

    void AddJerseyBarrier(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 groundPos, Quaternion rot)
    {
        Color concreteLow = new Color(0.48f, 0.49f, 0.47f);
        Color concreteTop = new Color(0.58f, 0.59f, 0.56f);
        Color stripeAmber = new Color(0.86f, 0.55f, 0.14f);
        Color stripeDark = new Color(0.18f, 0.20f, 0.22f);

        // Wide flared base + narrower upper wall
        AddBox(verts, cols, tris, groundPos + Vector3.up * 0.14f, rot, new Vector3(2.35f, 0.28f, 0.58f), concreteLow);
        AddBox(verts, cols, tris, groundPos + Vector3.up * 0.47f, rot, new Vector3(2.30f, 0.38f, 0.34f), concreteTop);
        AddBox(verts, cols, tris, groundPos + Vector3.up * 0.75f, rot, new Vector3(2.26f, 0.18f, 0.22f), concreteTop);

        // High-vis hazard reflectors along top ridge
        for (int s = -2; s <= 2; s++)
        {
            Color cap = (s & 1) == 0 ? stripeAmber : stripeDark;
            Vector3 offset = rot * new Vector3(s * 0.40f, 0.855f, 0f);
            AddBox(verts, cols, tris, groundPos + offset, rot, new Vector3(0.36f, 0.042f, 0.23f), cap);
        }
    }

    void AddTimberPallet(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 groundPos, Quaternion rot, System.Random rng)
    {
        Color palletWood = new Color(0.40f, 0.30f, 0.19f);
        Color plankA = new Color(0.50f, 0.37f, 0.22f);
        Color plankB = new Color(0.43f, 0.32f, 0.19f);

        // 3 bottom runners
        for (int r = -1; r <= 1; r++)
            AddBox(verts, cols, tris, groundPos + rot * new Vector3(0f, 0.055f, r * 0.44f), rot,
                new Vector3(1.75f, 0.11f, 0.12f), palletWood * 0.85f);

        // 5 deck slats
        for (int s = -2; s <= 2; s++)
            AddBox(verts, cols, tris, groundPos + rot * new Vector3(s * 0.36f, 0.125f, 0f), rot,
                new Vector3(0.21f, 0.038f, 1.06f), palletWood);

        // Three neat layers of stacked construction timbers
        for (int layer = 0; layer < 3; layer++)
        {
            int count = layer == 2 ? 3 : 4;
            float y = 0.21f + layer * 0.135f;
            float startZ = -(count - 1) * 0.13f;
            for (int b = 0; b < count; b++)
            {
                float z = startZ + b * 0.26f;
                float len = NextRange(rng, 1.56f, 1.82f);
                Color c = ((b + layer) & 1) == 0 ? plankA : plankB;
                AddBox(verts, cols, tris, groundPos + rot * new Vector3(NextRange(rng, -0.05f, 0.05f), y, z),
                    rot, new Vector3(len, 0.125f, 0.21f), c * (0.96f + layer * 0.04f));
            }
        }
    }

    void AddGravelMound(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 groundPos, float radius, float height, System.Random rng)
    {
        Color soilBase = new Color(0.35f, 0.33f, 0.30f);
        Color soilTop = new Color(0.47f, 0.45f, 0.41f);
        int sides = 10;
        Vector3 apex = groundPos + new Vector3(NextRange(rng, -0.16f, 0.16f), height, NextRange(rng, -0.16f, 0.16f));

        var ring = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float ang = i * Mathf.PI * 2f / sides;
            float r = radius * NextRange(rng, 0.84f, 1.14f);
            ring[i] = groundPos + new Vector3(Mathf.Cos(ang) * r, -0.05f, Mathf.Sin(ang) * r);
        }

        for (int i = 0; i < sides; i++)
        {
            Vector3 p0 = ring[i];
            Vector3 p1 = ring[(i + 1) % sides];
            Vector3 mid = (p0 + p1 + apex) * (1f / 3f);
            AddTriOutward(verts, cols, tris, apex, p1, p0, soilTop, soilBase, soilBase, mid - groundPos + Vector3.up * 0.3f);
        }

        // Three small embedded rocks around the skirt of the pile
        for (int k = 0; k < 3; k++)
        {
            float ang = NextRange(rng, 0f, Mathf.PI * 2f);
            float dist = radius * NextRange(rng, 0.55f, 0.90f);
            float rScale = NextRange(rng, 0.20f, 0.36f);
            Vector3 rp = groundPos + new Vector3(Mathf.Cos(ang) * dist, rScale * 0.25f, Mathf.Sin(ang) * dist);
            AddRock(verts, cols, tris, rp, rScale, new Color(0.44f, 0.44f, 0.41f), rng);
        }
    }

    // ── Procedural geometry builders (guaranteed outward flat normals) ─────
    void AddConifer(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 root, Quaternion rot, float totalHeight, float baseRadius, Color foliage, System.Random rng)
    {
        float trunkH = totalHeight * 0.30f;
        float trunkR0 = Mathf.Clamp(baseRadius * 0.16f, 0.14f, 0.34f);
        float trunkR1 = trunkR0 * 0.58f;
        Color barkDark = new Color(0.19f, 0.14f, 0.10f);
        Color barkMid = new Color(0.27f, 0.20f, 0.14f);
        AddFrustum(verts, cols, tris, root, rot, 0f, trunkH + 0.35f, trunkR0, trunkR1, 6, barkDark, barkMid, false);

        // Four stacked conical foliage tiers
        int tiers = 4;
        float startY = trunkH;
        float span = totalHeight - startY;
        for (int i = 0; i < tiers; i++)
        {
            float frac = (float)i / tiers;
            float tierBaseY = startY + span * (frac * 0.76f);
            float tierTopY = i == tiers - 1
                ? totalHeight
                : startY + span * ((frac + 0.44f) * 0.88f);
            float tierRadius = baseRadius * Mathf.Lerp(1.0f, 0.34f, frac);
            float yaw = i * 28f + NextRange(rng, -10f, 10f);
            Quaternion tierRot = rot * Quaternion.Euler(0f, yaw, 0f);
            Color rimCol = foliage * Mathf.Lerp(0.84f, 1.06f, frac);
            Color tipCol = foliage * Mathf.Lerp(1.02f, 1.24f, frac);
            Color underCol = foliage * 0.62f;
            AddCone(verts, cols, tris, root, tierRot, tierBaseY, tierTopY, tierRadius, 7, rimCol, tipCol, underCol);
        }
    }

    static readonly Vector3[] IcoVerts = BuildUnitIcosahedronVerts();
    static readonly int[] IcoTris =
    {
        0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
        1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
        4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
    };

    static Vector3[] BuildUnitIcosahedronVerts()
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new[]
        {
            new Vector3(-1,  t,  0), new Vector3( 1,  t,  0), new Vector3(-1, -t,  0), new Vector3( 1, -t,  0),
            new Vector3( 0, -1,  t), new Vector3( 0,  1,  t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
            new Vector3( t,  0, -1), new Vector3( t,  0,  1), new Vector3(-t,  0, -1), new Vector3(-t,  0,  1)
        };
        for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
        return v;
    }

    void AddRock(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 center, float scale, Color baseColor, System.Random rng)
    {
        Quaternion rot = Quaternion.Euler(NextRange(rng, 0f, 360f), NextRange(rng, 0f, 360f), NextRange(rng, 0f, 360f));
        Vector3 stretch = new Vector3(
            scale * NextRange(rng, 0.85f, 1.35f),
            scale * NextRange(rng, 0.52f, 0.82f),
            scale * NextRange(rng, 0.85f, 1.35f));

        float p1 = NextRange(rng, 0f, 6.28f), p2 = NextRange(rng, 0f, 6.28f);
        var pts = new Vector3[IcoVerts.Length];
        for (int i = 0; i < IcoVerts.Length; i++)
        {
            Vector3 d = IcoVerts[i];
            float lump = 1f + 0.16f * Mathf.Sin(d.x * 3.1f + p1) * Mathf.Cos(d.z * 2.9f + p2)
                + 0.10f * Mathf.Sin(d.y * 4.2f - p1);
            Vector3 local = Vector3.Scale(rot * d, stretch) * lump;
            pts[i] = center + local;
        }

        for (int i = 0; i < IcoTris.Length; i += 3)
        {
            Vector3 a = pts[IcoTris[i]], b = pts[IcoTris[i + 1]], c = pts[IcoTris[i + 2]];
            Vector3 faceCenter = (a + b + c) * (1f / 3f);
            float heightBias = Mathf.Clamp01((faceCenter.y - (center.y - stretch.y)) / Mathf.Max(0.1f, stretch.y * 2f));
            Color fc = baseColor * Mathf.Lerp(0.76f, 1.12f, heightBias);
            AddTriOutward(verts, cols, tris, a, b, c, fc, fc, fc, faceCenter - center);
        }
    }

    void AddBush(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 root, float radius, Color baseColor, System.Random rng)
    {
        int lobes = 3;
        for (int l = 0; l < lobes; l++)
        {
            float ang = l * (Mathf.PI * 2f / lobes) + NextRange(rng, -0.5f, 0.5f);
            float dist = l == 0 ? 0f : radius * NextRange(rng, 0.35f, 0.65f);
            float r = radius * (l == 0 ? 0.78f : NextRange(rng, 0.48f, 0.68f));
            Vector3 c = root + new Vector3(Mathf.Cos(ang) * dist, r * 0.52f, Mathf.Sin(ang) * dist);
            Color lobeCol = baseColor * NextRange(rng, 0.88f, 1.12f);
            AddRock(verts, cols, tris, c, r, lobeCol, rng);
        }
    }

    void AddGrassTuft(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 root, float height, Color baseColor, Color tipColor, System.Random rng)
    {
        int blades = 5;
        for (int i = 0; i < blades; i++)
        {
            float ang = i * (Mathf.PI * 2f / blades) + NextRange(rng, -0.35f, 0.35f);
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            float w = height * 0.14f;
            float h = height * NextRange(rng, 0.72f, 1.15f);
            float lean = h * NextRange(rng, 0.25f, 0.55f);

            Vector3 b0 = root + dir * 0.04f - side * w;
            Vector3 b1 = root + dir * 0.04f + side * w;
            Vector3 tip = root + dir * (0.04f + lean) + Vector3.up * h;

            // Double-sided blade so tuft reads cleanly from any VR viewing angle
            AddTriRaw(verts, cols, tris, b0, tip, b1, baseColor, tipColor, baseColor);
            AddTriRaw(verts, cols, tris, b0, b1, tip, baseColor, baseColor, tipColor);
        }
    }

    void AddFrustum(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 origin, Quaternion rot, float y0, float y1, float r0, float r1, int sides,
        Color c0, Color c1, bool capBottom)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides;
            float a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 b0 = origin + rot * new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
            Vector3 b1 = origin + rot * new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
            Vector3 t0 = origin + rot * new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
            Vector3 t1 = origin + rot * new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
            float am = (a0 + a1) * 0.5f;
            Vector3 outDir = rot * new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am));
            AddQuadOutward(verts, cols, tris, b0, t0, t1, b1, c0, c1, c1, c0, outDir);

            if (capBottom)
            {
                Vector3 bc = origin + rot * new Vector3(0f, y0, 0f);
                AddTriOutward(verts, cols, tris, bc, b0, b1, c0, c0, c0, rot * Vector3.down);
            }
        }
    }

    void AddCone(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 origin, Quaternion rot, float y0, float y1, float radius, int sides,
        Color rimCol, Color tipCol, Color underCol)
    {
        Vector3 apex = origin + rot * new Vector3(0f, y1, 0f);
        Vector3 baseCenter = origin + rot * new Vector3(0f, y0, 0f);
        Vector3 downDir = rot * Vector3.down;

        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides;
            float a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 p0 = origin + rot * new Vector3(Mathf.Cos(a0) * radius, y0, Mathf.Sin(a0) * radius);
            Vector3 p1 = origin + rot * new Vector3(Mathf.Cos(a1) * radius, y0, Mathf.Sin(a1) * radius);
            float am = (a0 + a1) * 0.5f;
            Vector3 outDir = rot * new Vector3(Mathf.Cos(am), 0.35f, Mathf.Sin(am));
            AddTriOutward(verts, cols, tris, apex, p1, p0, tipCol, rimCol, rimCol, outDir);
            AddTriOutward(verts, cols, tris, baseCenter, p0, p1, underCol, underCol, underCol, downDir);
        }
    }

    void AddBeam(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 a, Vector3 b, float width, float height, Color color)
    {
        Vector3 delta = b - a;
        float len = delta.magnitude;
        if (len < 0.001f) return;
        Quaternion rot = Quaternion.LookRotation(delta / len, Vector3.up);
        AddBox(verts, cols, tris, (a + b) * 0.5f, rot, new Vector3(width, height, len), color);
    }

    void AddBox(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 center, Quaternion rot, Vector3 size, Color color)
    {
        Vector3 h = size * 0.5f;
        Vector3 p000 = center + rot * new Vector3(-h.x, -h.y, -h.z);
        Vector3 p100 = center + rot * new Vector3( h.x, -h.y, -h.z);
        Vector3 p110 = center + rot * new Vector3( h.x,  h.y, -h.z);
        Vector3 p010 = center + rot * new Vector3(-h.x,  h.y, -h.z);
        Vector3 p001 = center + rot * new Vector3(-h.x, -h.y,  h.z);
        Vector3 p101 = center + rot * new Vector3( h.x, -h.y,  h.z);
        Vector3 p111 = center + rot * new Vector3( h.x,  h.y,  h.z);
        Vector3 p011 = center + rot * new Vector3(-h.x,  h.y,  h.z);

        AddQuadOutward(verts, cols, tris, p000, p010, p110, p100, color, color, color, color, rot * Vector3.back);
        AddQuadOutward(verts, cols, tris, p101, p111, p011, p001, color, color, color, color, rot * Vector3.forward);
        AddQuadOutward(verts, cols, tris, p001, p011, p010, p000, color, color, color, color, rot * Vector3.left);
        AddQuadOutward(verts, cols, tris, p100, p110, p111, p101, color, color, color, color, rot * Vector3.right);
        AddQuadOutward(verts, cols, tris, p010, p011, p111, p110, color, color, color, color, rot * Vector3.up);
        AddQuadOutward(verts, cols, tris, p001, p000, p100, p101, color, color, color, color, rot * Vector3.down);
    }

    void AddQuadOutward(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd, Vector3 expectedOutward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), expectedOutward) >= 0f)
        {
            AddTriRaw(verts, cols, tris, a, b, c, ca, cb, cc);
            AddTriRaw(verts, cols, tris, a, c, d, ca, cc, cd);
        }
        else
        {
            AddTriRaw(verts, cols, tris, a, c, b, ca, cc, cb);
            AddTriRaw(verts, cols, tris, a, d, c, ca, cd, cc);
        }
    }

    void AddTriOutward(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc, Vector3 expectedOutward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), expectedOutward) >= 0f)
            AddTriRaw(verts, cols, tris, a, b, c, ca, cb, cc);
        else
            AddTriRaw(verts, cols, tris, a, c, b, ca, cc, cb);
    }

    void AddTriRaw(List<Vector3> verts, List<Color> cols, List<int> tris,
        Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
    {
        int s = verts.Count;
        verts.Add(transform.InverseTransformPoint(a));
        verts.Add(transform.InverseTransformPoint(b));
        verts.Add(transform.InverseTransformPoint(c));
        cols.Add(ca);
        cols.Add(cb);
        cols.Add(cc);
        tris.Add(s);
        tris.Add(s + 1);
        tris.Add(s + 2);
    }

    static bool IsTooClose(List<Vector2> existing, Vector2 candidate, float minDist)
    {
        float sq = minDist * minDist;
        for (int i = 0; i < existing.Count; i++)
            if ((existing[i] - candidate).sqrMagnitude < sq) return true;
        return false;
    }

    static float NextFloat(System.Random rng) => (float)rng.NextDouble();
    static float NextRange(System.Random rng, float min, float max) => Mathf.Lerp(min, max, (float)rng.NextDouble());

    // ── Track containment ──────────────────────────────────────────────────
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
        Release(generated); Release(landscapeMesh); Release(markerMesh); Release(sceneryMesh);
        Release(surfaceMaterial); Release(runtimeSceneryMaterial);
        generated = null; landscapeMesh = markerMesh = sceneryMesh = null;
        surfaceMaterial = runtimeSceneryMaterial = null;
    }
    static void Release(Object item)
    {
        if (!item) return;
        if (Application.isPlaying) Destroy(item); else DestroyImmediate(item);
    }
}
