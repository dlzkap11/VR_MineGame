using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Assets/Imports/Prefabs 의 로우폴리 프리팹으로 "산중 채굴장" 맵을 현재 씬에 만든다.
/// 다시 실행하면 기존 Map 을 지우고 같은 시드로 똑같이 다시 만든다.
/// </summary>
public static class MiningMapBuilder
{
    const string PrefabRoot = "Assets/Imports/Prefabs/";
    const string MapName = "Map";
    const int Seed = 20260919;
    const float Tile = 100f;     // CPT_Terrain_L / CPT_River_L 타일 한 변 (피벗은 모서리)
    const int GridRadius = 3;    // 7x7 타일 (-350 ~ 350)
    const float WaterLevel = -0.6f;

    static readonly string[] LegacyObjects = { "CPT_Island_H_a_01_LOD", "CPT_Island_H_a_06_LOD" };
    const string MineralFolder = "Assets/Imports/NV3D/Shatter Stone/Low Poly/Prefabs/Minerals";
    const string XROriginPrefab ="Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

    // 레이아웃 (월드 좌표, XZ). 채굴장 중심/반경은 구덩이 타일(QuarryTile)을 측정해서 정한다.
    const string QuarryTile = "CPT_Terrain_L_c_12";
    static Vector2 QuarryCenter;
    static float QuarryRadius;
    static readonly Vector2 CampCenter = new Vector2(0f, 24f);
    static readonly Vector2 SpawnPoint = new Vector2(0f, 18f);
    const float PathHalfWidth = 4f;
    const float BoundaryHalfSize = 240f; // 산 기슭. 이 밖으로는 걸어 나갈 수 없다.

    static Random rng;
    static Transform groundRoot, riverRoot, mountainRoot;
    static readonly List<(Vector2 pos, float radius)> occupied = new List<(Vector2, float)>();
    static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    static string pitInfo;

    [MenuItem("Tools/Map/Build Mining Map")]
    public static void BuildMenu() => Debug.Log(Build());

    public static string Build()
    {
        rng = new Random(Seed);
        occupied.Clear();
        counts.Clear();

        var scene = EditorSceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == MapName || LegacyObjects.Contains(go.name))
                Undo.DestroyObjectImmediate(go);

        var map = new GameObject(MapName);
        Undo.RegisterCreatedObjectUndo(map, "Build Mining Map");

        groundRoot = Group(map, "Ground");
        riverRoot = Group(map, "River");
        mountainRoot = Group(map, "Mountains");

        BuildGround();
        BuildRiver();
        BuildMountains();
        Physics.SyncTransforms();
        FindQuarryPit();

        BuildQuarry(Group(map, "Quarry"));
        BuildCamp(Group(map, "Camp"), map.transform);
        BuildPath(Group(map, "Path"));
        BuildForest(Group(map, "Forest"));
        BuildLumber(Group(map, "Lumber"));
        BuildVegetation(Group(map, "Vegetation"));
        BuildSky(Group(map, "Sky"));
        BuildBoundary(Group(map, "Boundary"));

        // 구름(Sky)은 CloudDrift 로 움직이므로 Static 에서 뺀다. (Static Batching 되면 움직여도 화면에 반영되지 않는다)
        var sky = map.transform.Find("Sky");
        foreach (var t in map.GetComponentsInChildren<Transform>(true))
            if (!t.IsChildOf(sky))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);

        // 광석은 맞으면 흔들리고 부서져야 하므로 Static 처리 뒤에 넣는다.
        BuildOres(map.transform.Find("Quarry/OreSpawnPoints"));

        var rigInfo = PlaceXROrigin();
        EditorSceneManager.MarkSceneDirty(scene);

        var sb = new StringBuilder("[MiningMapBuilder] ");
        foreach (var kv in counts) sb.Append($"{kv.Key}={kv.Value} ");
        sb.Append($"total={counts.Values.Sum()} | {pitInfo} | {rigInfo}");
        return sb.ToString();
    }

    // ---------- 지형 ----------

    static void BuildGround()
    {
        // 바깥 링: 바위 언덕(b_09~), 절벽 언덕(e, f), 큰 바위산(g)
        var ring2 = LoadAll("Terrain/L", @"_(b_(09|[1-4]\d)|[efg]_\d+)$");
        var core = new Dictionary<(int, int), string>
        {
            { (0, 0), "CPT_Terrain_L_a_01" },   // 캠프, 길
            { (0, 1), QuarryTile },             // 채굴장 (회색 구덩이)
            { (-1, 1), "CPT_Terrain_L_e_18" },  // 채굴장 옆 바위 언덕
            { (-1, 0), "CPT_Terrain_L_b_03" },  // 숲
            { (-1, -1), "CPT_Terrain_L_c_01" }, // 숲
            { (0, -1), "CPT_Terrain_L_a_01" },  // 남쪽 들판
        };

        for (int i = -GridRadius; i <= GridRadius; i++)
        for (int j = -GridRadius; j <= GridRadius; j++)
        {
            if (IsRiverTile(i, j)) continue;
            int ring = Mathf.Max(Mathf.Abs(i), Mathf.Abs(j));
            GameObject tile;
            int turns = 0;
            if (core.TryGetValue((i, j), out var coreName)) tile = Load("Terrain/L", coreName);
            else if (ring == 2) { tile = Pick(ring2); turns = rng.Next(4); }
            else tile = Load("Terrain/L", "CPT_Terrain_L_a_01");
            PlaceTile(tile, groundRoot, i, j, turns, "Ground");
        }
    }

    static bool IsRiverTile(int i, int j) => i == 1 && j <= 1;

    static void BuildRiver()
    {
        // 북동쪽 연못에서 남쪽으로 흐르는 강. 끝은 남쪽 산맥 아래로 사라진다.
        PlaceTile(Load("River/L", "CPT_River_End_L_a_01"), riverRoot, 1, 1, 0, "River");
        string[] straight = { "CPT_River_L_a_01", "CPT_River_L_a_02", "CPT_River_L_a_03", "CPT_River_L_a_04" };
        for (int j = 0; j >= -GridRadius; j--)
            PlaceTile(Load("River/L", straight[-j % straight.Length]), riverRoot, 1, j, 0, "River");

        var water = Load("Water", "Water_L_a_01");
        for (int j = 1; j >= -GridRadius; j--)
        {
            var go = Spawn(water, riverRoot, new Vector3(1 * Tile - Tile / 2, WaterLevel, j * Tile - Tile / 2), 0f, 1f, "Water");
            go.name = "Water_" + j;
        }
    }

    static void BuildMountains()
    {
        var big = LoadAll("Mountains/L", "CPT_Mountain_L_[ade]");
        var mid = LoadAll("Mountains/L", "CPT_Mountain_L_[bc]");
        for (int i = -GridRadius; i <= GridRadius; i++)
        for (int j = -GridRadius; j <= GridRadius; j++)
        {
            int ring = Mathf.Max(Mathf.Abs(i), Mathf.Abs(j));
            var c = TileCenter(i, j);
            if (ring == GridRadius)
            {
                var p = c + new Vector2(Range(-15, 15), Range(-15, 15));
                Spawn(Pick(big), mountainRoot, new Vector3(p.x, -1f, p.y), Range(0, 360), Range(1.6f, 2.4f), "Mountains");
                Occupy(p, 80f);
            }
            else if (ring == 2 && j == 2 && i != 1)
            {
                // 채굴장 뒤쪽 가까운 산
                var p = c + new Vector2(Range(-10, 10), Range(10, 25));
                Spawn(Pick(mid), mountainRoot, new Vector3(p.x, -0.5f, p.y), Range(0, 360), Range(1.0f, 1.4f), "Mountains");
                Occupy(p, 45f);
            }
        }
    }

    // ---------- 채굴장 ----------

    /// <summary>구덩이 타일의 높이를 샘플링해서 채굴장 중심과 반경을 정한다.</summary>
    static void FindQuarryPit()
    {
        var tileCenter = TileCenter(0, 1);
        float minH = float.MaxValue;
        var samples = new List<(Vector2 p, float h)>();
        for (float x = -45; x <= 45; x += 2.5f)
        for (float z = -45; z <= 45; z += 2.5f)
        {
            var p = tileCenter + new Vector2(x, z);
            float h = GroundHeight(p);
            samples.Add((p, h));
            minH = Mathf.Min(minH, h);
        }
        // 가장 깊은 곳 기준으로 절반 깊이보다 낮은 영역을 구덩이로 본다.
        var pit = samples.Where(s => s.h < minH * 0.5f).ToList();
        QuarryCenter = new Vector2(pit.Average(s => s.p.x), pit.Average(s => s.p.y));
        QuarryRadius = Mathf.Clamp(pit.Max(s => (s.p - QuarryCenter).magnitude), 12f, 30f);
        pitInfo = $"pit depth={-minH:F1}m radius={QuarryRadius:F1}m center={QuarryCenter}";
    }

    static void BuildQuarry(Transform root)
    {
        var walls = LoadAll("Rocks/Rock_Walls", "Rock_Wall_0[1-6]");
        var bigRocks = LoadAll("Rocks/Sharp_Rocks", "^Rocks?_Sharp_l");
        var midRocks = LoadAll("Rocks/Sharp_Rocks", "^Rocks?_Sharp_m").Concat(LoadAll("Rocks/Round_Rocks", "_m_")).Concat(LoadAll("Rocks/Square_Rocks", "^Rocks_Square_m")).ToList();
        var rubble = LoadAll("Rocks/Sharp_Rocks", "_s_").Concat(LoadAll("Rocks/Round_Rocks", "_m_")).ToList();
        var crystalBig = LoadAll("Crystals", "^Crystals_l");
        var crystalMid = LoadAll("Crystals", "^Crystal_m");
        var arch = Load("Rocks/Rock_Arches", "Rock_Arch_02");
        var deadTrees = LoadAll("Trees/Dead_Trees", "_m_");

        // 구덩이 가장자리를 바위로 둘러싸고, 남쪽(캠프 방향) 입구에만 아치를 둔다.
        const float gapCenter = 270f, gapHalf = 20f;
        float rim = QuarryRadius + 3f;
        for (float a = 0; a < 360; a += 10f)
        {
            if (Mathf.Abs(Mathf.DeltaAngle(a, gapCenter)) < gapHalf) continue;
            var p = QuarryCenter + Polar(a + Range(-3, 3), rim + Range(-1f, 1.5f));
            bool wall = rng.NextDouble() < 0.5;
            SpawnOnGround(wall ? Pick(walls) : Pick(bigRocks), root, p, a + 90 + Range(-25, 25),
                wall ? Range(0.9f, 1.3f) : Range(0.7f, 1.1f), "QuarryWall", 0.4f);
            if (rng.NextDouble() < 0.4)
            {
                var back = QuarryCenter + Polar(a + Range(-5, 5), rim + Range(5, 9));
                SpawnOnGround(Pick(bigRocks), root, back, Range(0, 360), Range(0.6f, 1.0f), "QuarryWall", 0.4f);
            }
        }

        var gate = QuarryCenter + Polar(gapCenter, rim);
        SpawnOnGround(arch, root, gate, 0f, 1.0f, "QuarryGate", 0.3f);

        // 벽 안쪽을 따라 크리스탈 군집
        for (int k = 0; k < 7; k++)
        {
            float a = 300f + k * (300f / 7f) + Range(-6, 6);
            if (Mathf.Abs(Mathf.DeltaAngle(a, gapCenter)) < gapHalf + 10) continue;
            var p = QuarryCenter + Polar(a, QuarryRadius - Range(4, 7));
            SpawnOnGround(Pick(crystalBig), root, p, Range(0, 360), Range(0.9f, 1.3f), "Crystals", 0.2f);
            for (int m = 0; m < 3; m++)
                SpawnOnGround(Pick(crystalMid), root, p + Polar(Range(0, 360), Range(1.8f, 3.5f)), Range(0, 360), Range(0.8f, 1.2f), "Crystals", 0.15f);
        }

        // 채굴장 바닥의 바위 더미와 잔해
        for (int k = 0; k < 16; k++)
        {
            var p = QuarryCenter + Polar(Range(0, 360), Range(5, QuarryRadius - 8));
            if (NearPath(p, 3f)) continue;
            SpawnOnGround(Pick(midRocks), root, p, Range(0, 360), Range(1.2f, 2.2f), "QuarryRocks", 0.1f);
        }
        for (int k = 0; k < 40; k++)
        {
            var p = QuarryCenter + Polar(Range(0, 360), Range(2, QuarryRadius - 3));
            SpawnOnGround(Pick(rubble), root, p, Range(0, 360), Range(0.8f, 1.6f), "QuarryRubble", 0.05f);
        }

        // 채굴장 밖 마른 나무 몇 그루
        for (int k = 0; k < 6; k++)
        {
            var p = QuarryCenter + Polar(Range(10, 170), rim + Range(12, 20));
            if (Blocked(p, 3f)) continue;
            SpawnOnGround(Pick(deadTrees), root, p, Range(0, 360), Range(0.9f, 1.2f), "Trees", 0.3f);
            Occupy(p, 3f);
        }

        // 광석을 나중에 배치할 자리
        var ore = new GameObject("OreSpawnPoints").transform;
        ore.SetParent(root, false);
        for (int k = 0; k < 10; k++)
        {
            float a = 290f + k * 32f;
            var p = QuarryCenter + Polar(a, QuarryRadius - 3.5f);
            var sp = new GameObject($"OreSpawn_{k:00}").transform;
            sp.SetParent(ore, false);
            sp.position = new Vector3(p.x, GroundHeight(p), p.y);
        }

        Occupy(QuarryCenter, QuarryRadius + 10f);
    }

    /// <summary>
    /// 광석 자리마다 NV3D Shatter Stone 광석 노드(Mineral_1~6)를 2~3개씩 무리 지어 둔다.
    /// 부서진 조각(_Pieces)과 드롭(_Refined)은 OreNode 가 런타임에 만든다.
    /// </summary>
    static void BuildOres(Transform spawnPoints)
    {
        var minerals = Enumerable.Range(1, 6)
            .Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"{MineralFolder}/Mineral_{n}.prefab"))
            .ToList();
        if (minerals.Any(m => m == null)) throw new InvalidOperationException("광석 프리팹을 찾을 수 없음: " + MineralFolder);

        Physics.SyncTransforms();
        var placed = new List<Vector3>();
        foreach (Transform point in spawnPoints)
        {
            int clusterSize = rng.Next(2, 4);
            for (int k = 0, tries = 0; k < clusterSize && tries < 20; tries++)
            {
                var p2 = new Vector2(point.position.x, point.position.z) + (k == 0 && tries == 0 ? Vector2.zero : Polar(Range(0, 360), Range(0.9f, 1.8f)));
                var pos = new Vector3(p2.x, GroundHeight(p2), p2.y);
                if (placed.Any(o => (o - pos).sqrMagnitude < 0.8f * 0.8f) || !OnlyGroundAt(pos))
                    continue;

                var prefab = Pick(minerals);
                float scale = Range(1.0f, 1.3f);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, point);
                // 피벗이 메시 가운데라서 바닥 높이에 맞게 올리고 살짝 묻는다.
                float lift = -MeshBottom(prefab) * scale - 0.1f;
                go.transform.SetPositionAndRotation(pos + Vector3.up * lift, Quaternion.Euler(0, Range(0, 360), 0) * prefab.transform.rotation);
                go.transform.localScale = prefab.transform.localScale * scale;
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                placed.Add(pos);
                Count("Ores");
                k++;
            }
        }
    }

    // 광석 자리 주변에 지형 말고 다른 콜라이더(바위, 크리스탈)가 있으면 피한다.
    static bool OnlyGroundAt(Vector3 pos)
    {
        foreach (var c in Physics.OverlapSphere(pos + Vector3.up * 0.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            if (!c.transform.IsChildOf(groundRoot)) return false;
        return true;
    }

    static float MeshBottom(GameObject prefab)
    {
        float min = 0f;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null)
                min = Mathf.Min(min, mf.transform.TransformPoint(mf.sharedMesh.bounds.min).y - prefab.transform.position.y);
        return min;
    }

    // ---------- 캠프 / 스폰 ----------

    static void BuildCamp(Transform root, Transform map)
    {
        SpawnOnGround(Load("Props/Fireplace", "Fireplace_01"), root, CampCenter, 0f, 1.2f, "Camp", 0f);
        var logs = LoadAll("Wood/Logs/Pine_Logs", "").Concat(LoadAll("Wood/Logs/Oak_Logs", "")).ToList();
        var shortLogs = logs.Where(l => Size(l).x < 4f && Size(l).z < 4f).ToList();
        if (shortLogs.Count == 0) shortLogs = logs;
        // 모닥불 양옆 통나무 의자 (스폰에서 채굴장 쪽 시야는 비워 둔다)
        foreach (float a in new[] { 0f, 180f })
            SpawnOnGround(Pick(shortLogs), root, CampCenter + Polar(a, 3.2f), 0f, 1f, "Camp", 0.05f);
        var firewood = LoadAll("Wood/Firewood/Pine_Firewood", "").Concat(LoadAll("Wood/Firewood/Oak_Firewood", "")).ToList();
        for (int k = 0; k < 4; k++)
            SpawnOnGround(Pick(firewood), root, CampCenter + new Vector2(4.5f + k * 0.6f, 1.5f), Range(-20, 20), 1.3f, "Camp", 0f);
        var stumps = LoadAll("Wood/Stumps", "_0[4-9]|_1");
        SpawnOnGround(Pick(stumps), root, CampCenter + new Vector2(-3.5f, -3f), Range(0, 360), 1f, "Camp", 0.05f);

        var spawn = new GameObject("PlayerSpawn").transform;
        spawn.SetParent(map, false);
        spawn.position = new Vector3(SpawnPoint.x, GroundHeight(SpawnPoint), SpawnPoint.y);
        spawn.rotation = Quaternion.LookRotation(new Vector3(QuarryCenter.x - SpawnPoint.x, 0, QuarryCenter.y - SpawnPoint.y));

        Occupy(CampCenter, 9f);
        Occupy(SpawnPoint, 3f);
    }

    static void BuildPath(Transform root)
    {
        // 캠프에서 채굴장 입구까지 작은 돌로 길 가장자리를 표시한다.
        var stones = LoadAll("Rocks/Flat_Rocks", "_m_").Concat(LoadAll("Rocks/Round_Rocks", "_m_")).ToList();
        float start = CampCenter.y + 8f, end = QuarryCenter.y - QuarryRadius - 5f;
        for (float z = start; z < end; z += 3.5f)
            foreach (float side in new[] { -1f, 1f })
            {
                var p = new Vector2(side * (PathHalfWidth + Range(0.2f, 1.2f)), z + Range(-1, 1));
                SpawnOnGround(Pick(stones), root, p, Range(0, 360), Range(0.6f, 1.1f), "Path", 0.05f);
            }
    }

    // ---------- 숲 / 목재 ----------

    static void BuildForest(Transform root)
    {
        var pines = LoadAll("Trees/Pine_Trees", "^Pine_Tree_[lm]_");
        var firs = LoadAll("Trees/Fir_Trees", "^Fir_Tree_m_");
        var oaks = LoadAll("Trees/Oak_Trees", "^Oak_Tree_[lm]_");
        var birches = LoadAll("Trees/Birch_Trees", "^Birch_Tree_[lm]_");

        // 서쪽, 남쪽은 빽빽한 침엽수림, 강 건너 동쪽은 활엽수, 바깥쪽 링은 드문드문
        ScatterTrees(root, 90, () => new Vector2(Range(-150, -30), Range(-150, 60)), new[] { pines, pines, firs, birches }, 6f);
        ScatterTrees(root, 50, () => new Vector2(Range(-30, 50), Range(-150, 10)), new[] { pines, firs, oaks }, 7f);
        ScatterTrees(root, 40, () => new Vector2(Range(90, 150), Range(-150, 40)), new[] { oaks, birches, birches }, 8f);
        ScatterTrees(root, 70, () =>
        {
            float a = Range(0, 360), r = Range(160, 240);
            return Polar(a, r);
        }, new[] { pines, firs, oaks, birches }, 9f);
    }

    static void ScatterTrees(Transform root, int count, Func<Vector2> sample, List<GameObject>[] pools, float spacing)
    {
        int placed = 0;
        for (int tries = 0; placed < count && tries < count * 20; tries++)
        {
            var p = sample();
            if (Blocked(p, spacing * 0.5f) || !TryGround(p, out var hit, out bool onRiver) || onRiver || hit.normal.y < 0.85f) continue;
            var pool = pools[rng.Next(pools.Length)];
            Spawn(Pick(pool), root, hit.point + Vector3.down * 0.3f, Range(0, 360), Range(0.85f, 1.2f), "Trees");
            Occupy(p, spacing * 0.5f);
            placed++;
        }
    }

    static void BuildLumber(Transform root)
    {
        var stumps = LoadAll("Wood/Stumps", "^(Pine|Oak|Birch)");
        var logs = LoadAll("Wood/Logs/Pine_Logs", "").Concat(LoadAll("Wood/Logs/Birch_Logs", "")).ToList();
        // 숲 가장자리 벌목 흔적
        for (int k = 0; k < 18; k++)
        {
            var p = new Vector2(Range(-45, -12), Range(-30, 45));
            if (Blocked(p, 1.5f)) continue;
            SpawnOnGround(Pick(stumps), root, p, Range(0, 360), Range(0.9f, 1.3f), "Lumber", 0.1f);
            Occupy(p, 1.5f);
        }
        for (int k = 0; k < 6; k++)
        {
            var p = new Vector2(Range(-40, -14), Range(-20, 40));
            if (Blocked(p, 3f)) continue;
            SpawnOnGround(Pick(logs), root, p, Range(0, 360), 1f, "Lumber", 0.05f);
            Occupy(p, 3f);
        }
    }

    // ---------- 식생 / 하늘 ----------

    static void BuildVegetation(Transform root)
    {
        var bushes = LoadAll("Vegetation/Bushes/Bush", "").Concat(LoadAll("Vegetation/Bushes/FlowerBush", "")).ToList();
        var grass = LoadAll("Vegetation/Grass/Grass3D", "").Concat(LoadAll("Vegetation/Grass/MeshGrass", "")).ToList();
        var flowers = LoadAll("Vegetation/Flowers", "");
        var plants = LoadAll("Vegetation/Plants", "");
        var mushrooms = LoadAll("Vegetation/Mushrooms", "");

        // 풀과 꽃은 플레이어가 주로 다니는 캠프~채굴장 주변에 몰아서 뿌린다.
        Func<Vector2> core = () => new Vector2(Range(-150, 150), Range(-150, 150));
        Func<Vector2> near = () => CampCenter + new Vector2(0, 20) + Polar(Range(0, 360), 90f * Mathf.Sqrt((float)rng.NextDouble()));
        Func<Vector2> forest = () => new Vector2(Range(-150, -30), Range(-150, 60));
        ScatterSmall(root, bushes, 70, core, 1.5f, 0.8f, 1.3f);
        ScatterSmall(root, grass, 320, near, 0.5f, 1.5f, 2.5f);
        ScatterSmall(root, flowers, 160, near, 0.4f, 1.2f, 1.8f);
        ScatterSmall(root, plants, 60, near, 0.6f, 1.0f, 1.5f);
        ScatterSmall(root, mushrooms, 30, forest, 0.3f, 1.0f, 1.8f);
    }

    static void ScatterSmall(Transform root, List<GameObject> pool, int count, Func<Vector2> sample, float radius, float sMin, float sMax)
    {
        int placed = 0;
        for (int tries = 0; placed < count && tries < count * 20; tries++)
        {
            var p = sample();
            if (Blocked(p, radius) || !TryGround(p, out var hit, out bool onRiver) || onRiver || hit.normal.y < 0.8f) continue;
            var go = Spawn(Pick(pool), root, hit.point + Vector3.down * 0.05f, Range(0, 360), Range(sMin, sMax), "Vegetation");
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            placed++;
        }
    }

    static void BuildSky(Transform root)
    {
        var clouds = LoadAll("Clouds", "");
        for (int k = 0; k < 14; k++)
        {
            var p = Polar(Range(0, 360), Range(150, 400));
            Spawn(Pick(clouds), root, new Vector3(p.x, Range(170, 240), p.y), Range(0, 360), Range(3f, 5f), "Clouds");
        }
        root.gameObject.AddComponent<CloudDrift>();
    }

    /// <summary>
    /// 둘레 산은 45° 보다 완만해서 걸어서 넘을 수 있으므로, 산 기슭에 보이지 않는 벽을 세운다.
    /// </summary>
    static void BuildBoundary(Transform root)
    {
        const float thickness = 4f, bottom = -20f, top = 200f;
        float length = BoundaryHalfSize * 2 + thickness;
        var walls = new (string name, Vector3 center, Vector3 size)[]
        {
            ("Wall_N", new Vector3(0, 0, BoundaryHalfSize), new Vector3(length, 0, thickness)),
            ("Wall_S", new Vector3(0, 0, -BoundaryHalfSize), new Vector3(length, 0, thickness)),
            ("Wall_E", new Vector3(BoundaryHalfSize, 0, 0), new Vector3(thickness, 0, length)),
            ("Wall_W", new Vector3(-BoundaryHalfSize, 0, 0), new Vector3(thickness, 0, length)),
        };
        foreach (var (name, center, size) in walls)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = center + Vector3.up * (bottom + top) / 2;
            go.AddComponent<BoxCollider>().size = new Vector3(size.x, top - bottom, size.z);
            Count("Boundary");
        }
    }

    /// <summary>
    /// PlayerSpawn 위치에 XR Origin 을 둔다. 씬에 없으면 XRI Starter Assets 프리팹으로 만들고,
    /// 리그 밖에 따로 있던 카메라(기본 Main Camera)는 리그 카메라와 겹치므로 지운다.
    /// </summary>
    public static string PlaceXROrigin()
    {
        var spawn = GameObject.Find(MapName + "/PlayerSpawn");
        if (spawn == null) return "PlayerSpawn 이 없음: 먼저 맵을 만드세요.";
        var sb = new StringBuilder();

        var originType = Type.GetType("Unity.XR.CoreUtils.XROrigin, Unity.XR.CoreUtils");
        var found = originType != null ? UnityEngine.Object.FindObjectsByType(originType, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        GameObject rig;
        if (found.Length > 0)
        {
            rig = ((Component)found[0]).gameObject;
            Undo.RecordObject(rig.transform, "Place XR Origin");
        }
        else
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(XROriginPrefab);
            if (prefab == null) return "XR Origin 프리팹이 없음: " + XROriginPrefab;
            rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, spawn.scene);
            Undo.RegisterCreatedObjectUndo(rig, "Place XR Origin");
            sb.Append("XR Origin 생성, ");
        }
        rig.transform.SetPositionAndRotation(spawn.transform.position, Quaternion.Euler(0, spawn.transform.eulerAngles.y, 0));
        sb.Append($"위치 {rig.transform.position} 방향 {rig.transform.eulerAngles.y:F0}°");

        foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (cam.transform.parent != null || cam.transform.IsChildOf(rig.transform)) continue;
            sb.Append($", 기존 카메라 '{cam.name}' 삭제");
            Undo.DestroyObjectImmediate(cam.gameObject);
        }

        // XRI 가 런타임에 자동으로 만들기도 하지만, 씬에 명시적으로 하나 둔다.
        var managerType = Type.GetType("UnityEngine.XR.Interaction.Toolkit.XRInteractionManager, Unity.XR.Interaction.Toolkit");
        if (managerType != null && UnityEngine.Object.FindObjectsByType(managerType, FindObjectsSortMode.None).Length == 0)
        {
            var manager = new GameObject("XR Interaction Manager", managerType);
            Undo.RegisterCreatedObjectUndo(manager, "Add XR Interaction Manager");
            sb.Append(", XR Interaction Manager 추가");
        }

        EditorSceneManager.MarkSceneDirty(spawn.scene);
        return sb.ToString();
    }

    // ---------- 배치 도우미 ----------

    static void PlaceTile(GameObject prefab, Transform parent, int i, int j, int quarterTurns, string counter)
    {
        // 타일 피벗이 모서리라서, 타일 중심을 기준으로 회전시킨다.
        var center = TileCenter(i, j);
        var rot = Quaternion.Euler(0, quarterTurns * 90f, 0);
        var pos = new Vector3(center.x, 0, center.y) - rot * new Vector3(Tile / 2, 0, Tile / 2);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.SetPositionAndRotation(pos, rot * prefab.transform.rotation);
        go.name = $"{prefab.name} [{i},{j}]";
        Count(counter);
    }

    static GameObject Spawn(GameObject prefab, Transform parent, Vector3 pos, float yaw, float scale, string counter)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0) * prefab.transform.rotation);
        go.transform.localScale = prefab.transform.localScale * scale;
        Count(counter);
        return go;
    }

    static GameObject SpawnOnGround(GameObject prefab, Transform parent, Vector2 p, float yaw, float scale, string counter, float sink)
    {
        return Spawn(prefab, parent, new Vector3(p.x, GroundHeight(p) - sink, p.y), yaw, scale, counter);
    }

    static float GroundHeight(Vector2 p) => TryGround(p, out var hit, out _) ? hit.point.y : 0f;

    static bool TryGround(Vector2 p, out RaycastHit ground, out bool onRiver)
    {
        ground = default;
        onRiver = false;
        var hits = Physics.RaycastAll(new Vector3(p.x, 500f, p.y), Vector3.down, 1000f);
        foreach (var h in hits.OrderBy(h => h.distance))
        {
            var t = h.collider.transform;
            if (t.IsChildOf(groundRoot) || t.IsChildOf(mountainRoot) || t.IsChildOf(riverRoot))
            {
                ground = h;
                onRiver = t.IsChildOf(riverRoot) && h.point.y < -0.15f;
                return true;
            }
        }
        return false;
    }

    static bool Blocked(Vector2 p, float radius)
    {
        if (NearPath(p, radius + 1f)) return true;
        if ((p - QuarryCenter).magnitude < QuarryRadius + 10f + radius) return true;
        if ((p - CampCenter).magnitude < 9f + radius) return true;
        foreach (var (pos, r) in occupied)
            if ((p - pos).sqrMagnitude < (r + radius) * (r + radius)) return true;
        return false;
    }

    static bool NearPath(Vector2 p, float margin) =>
        Mathf.Abs(p.x) < PathHalfWidth + margin && p.y > CampCenter.y - 2f && p.y < QuarryCenter.y;

    static void Occupy(Vector2 p, float radius) => occupied.Add((p, radius));

    static Vector2 TileCenter(int i, int j) => new Vector2(i * Tile, j * Tile);
    static Vector2 Polar(float deg, float r) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)) * r;
    static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    static T Pick<T>(IList<T> list) => list[rng.Next(list.Count)];

    static Transform Group(GameObject map, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(map.transform, false);
        return t;
    }

    static void Count(string key) => counts[key] = counts.TryGetValue(key, out var n) ? n + 1 : 1;

    static Vector3 Size(GameObject prefab)
    {
        var mf = prefab.GetComponentInChildren<MeshFilter>();
        return mf != null && mf.sharedMesh != null ? Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale) : Vector3.one;
    }

    static GameObject Load(string folder, string name)
    {
        var path = $"{PrefabRoot}{folder}/{name}.prefab";
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) throw new InvalidOperationException("프리팹을 찾을 수 없음: " + path);
        return go;
    }

    static List<GameObject> LoadAll(string folder, string namePattern)
    {
        var regex = new Regex(namePattern);
        var list = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabRoot + folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(p => p, StringComparer.Ordinal)
            .Where(p => regex.IsMatch(System.IO.Path.GetFileNameWithoutExtension(p)))
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .ToList();
        if (list.Count == 0) throw new InvalidOperationException($"프리팹 없음: {folder} /{namePattern}/");
        return list;
    }
}
