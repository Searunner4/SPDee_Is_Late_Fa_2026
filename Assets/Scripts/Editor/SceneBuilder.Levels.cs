using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Builds Levels 1-4 from the text maps at the bottom of this file.
/// In Unity: menu bar → "S.P.Dee" → "Build Levels 1, 2 and 3" or "Build Level 4".
///
/// HOW TO EDIT A LEVEL: change the characters in its map, then run the menu item again.
/// Each character is one 1x1 tile. The bottom line of a map is extended down into solid ground.
///   #  ground            ^  spikes (put them on top of ground)
///   P  player start      G  goal (end of level)       C  checkpoint
///   B  beetle (stompable, walks back and forth)        H  hedgehog (NOT stompable)
///   W  wasp flying left/right (4 tiles)                V  wasp flying up/down (3 tiles)
///   T  tree (decoration) *  plant (decoration)         F  fence (decoration)
///   .  empty air
/// Rules of thumb for the player: it can jump about 3 tiles up and clear a 4-tile gap
/// (about 7 when sprinting), and it needs 2 empty tiles of headroom to stand.
/// </summary>
public static partial class SceneBuilder
{
    const int MapBaseRow = 3;       // map row (counted from the bottom) that sits at world y = 0
    const int MapFillDepth = -10;   // how deep the ground goes below the map
    const string ArtPath = "Assets/Art/Placeholder/";

    [MenuItem("S.P.Dee/Build Levels 1, 2 and 3")]
    public static void BuildLevels123()
    {
        if (!EditorUtility.DisplayDialog("Build Levels 1-3",
                "This replaces _Scene_Lvl_1, _Scene_Lvl_2 and _Scene_Lvl_3 with the designs in SceneBuilder.Levels.cs.\n\n" +
                "It also changes Level 0's goal so it leads to Level 1 instead of the Game Over screen. " +
                "Nothing else in Level 0 is changed.\n\nContinue?",
                "Build", "Cancel"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        int groundLayer = EnsureLayer("Ground");
        int enemyLayer = EnsureLayer("Enemies");
        if (groundLayer < 0 || enemyLayer < 0)
        {
            EditorUtility.DisplayDialog("Build Levels 1-3", "No free layer slots for Ground/Enemies.", "OK");
            return;
        }

        // Empty next-scene name = load the next scene in Build Settings.
        BuildLevelFromMap("_Scene_Lvl_1", Level1Map, "", groundLayer, enemyLayer);
        BuildLevelFromMap("_Scene_Lvl_2", Level2Map, "", groundLayer, enemyLayer);
        BuildLevelFromMap("_Scene_Lvl_3", Level3Map, "", groundLayer, enemyLayer); // → Level 4

        LinkToNextLevel(Level0Scene);
        SetBuildSettings();
        AssetDatabase.SaveAssets();

        EditorSceneManager.OpenScene(ScenesPath + "_Scene_Lvl_1.unity");
        EditorUtility.DisplayDialog("Build Levels 1-3",
            "Done! Built Levels 1, 2 and 3 and linked Level 0 → 1 → 2 → 3 → 4.\n\n" +
            "Press Play here to test Level 1, or play from _Start_Scene to go through them all.", "OK");
    }

    [MenuItem("S.P.Dee/Build Level 4")]
    public static void BuildLevel4()
    {
        if (!EditorUtility.DisplayDialog("Build Level 4",
                "This replaces _Scene_Lvl_4 with the Forest Exit design in SceneBuilder.Levels.cs.\n\n" +
                "It also changes Level 3's goal so it leads to Level 4 instead of the Game Over screen. " +
                "Nothing else in Level 3 is changed.\n\nContinue?",
                "Build", "Cancel"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        int groundLayer = EnsureLayer("Ground");
        int enemyLayer = EnsureLayer("Enemies");
        if (groundLayer < 0 || enemyLayer < 0)
        {
            EditorUtility.DisplayDialog("Build Level 4", "No free layer slots for Ground/Enemies.", "OK");
            return;
        }

        BuildLevelFromMap("_Scene_Lvl_4", Level4Map, GameOverScene, groundLayer, enemyLayer); // last level
        LinkToNextLevel("_Scene_Lvl_3");
        SetBuildSettings();
        AssetDatabase.SaveAssets();

        EditorSceneManager.OpenScene(ScenesPath + "_Scene_Lvl_4.unity");
        EditorUtility.DisplayDialog("Build Level 4",
            "Done! Built Level 4 and linked Level 3 → 4 → Game Over.\n\n" +
            "Press Play here to test Level 4, or play from _Start_Scene to go through every level.", "OK");
    }

    static void BuildLevelFromMap(string sceneName, string[] map, string nextScene, int groundLayer, int enemyLayer)
    {
        Scene scene = NewScene();
        int groundMask = 1 << groundLayer;
        int height = map.Length;
        int width = 0;
        foreach (string line in map) width = Mathf.Max(width, line.Length);

        // Map character at column x, row r (counted from the bottom). World y = r - MapBaseRow.
        char At(int x, int r)
        {
            if (r < 0 || r >= height) return '.';
            string line = map[height - 1 - r];
            return x < line.Length ? line[x] : '.';
        }

        // ---- tilemaps
        GameObject grid = new GameObject("Grid", typeof(Grid));
        Tilemap groundMap = CreateTilemap(grid.transform, "Ground", 0);
        Tilemap spikeMap = CreateTilemap(grid.transform, "Hazards", 1);
        Tilemap decoMap = CreateTilemap(grid.transform, "Decoration", 1);
        TileBase spikes = Tile("TileSpikes");

        var cells = new HashSet<Vector2Int>();
        Transform trees = new GameObject("Trees").transform;
        Transform enemies = new GameObject("Enemies").transform;
        Transform checkpoints = new GameObject("Checkpoints").transform;
        Vector3 start = new Vector3(5f, 2f, 0f);
        Vector2 goalPos = new Vector2(width - 6f, 1f);
        int beetles = 0, hedgehogs = 0, wasps = 0, checks = 0, treeCount = 0;

        for (int r = 0; r < height; r++)
        {
            for (int x = 0; x < width; x++)
            {
                char c = At(x, r);
                int y = r - MapBaseRow;
                Vector2 cellBottom = new Vector2(x + 0.5f, y);

                switch (c)
                {
                    case '#':
                        cells.Add(new Vector2Int(x, y));
                        if (r == 0)
                            for (int d = y - 1; d >= MapFillDepth; d--) cells.Add(new Vector2Int(x, d));
                        break;
                    case '^':
                        spikeMap.SetTile(new Vector3Int(x, y, 0), spikes);
                        break;
                    case '*':
                        decoMap.SetTile(new Vector3Int(x, y, 0), Tile("TilePlant" + (x % 12 + 1)));
                        break;
                    case 'F':
                        decoMap.SetTile(new Vector3Int(x, y, 0), Tile("TileFence" + (x % 6 + 1)));
                        break;
                    case 'T':
                        Sprite tree = PackSprite("Tree" + (x % 8 + 1));
                        if (tree != null)
                        {
                            var sr = CreateSprite(trees, "Tree" + (++treeCount), tree,
                                new Vector3(cellBottom.x, y + tree.bounds.extents.y - tree.bounds.center.y, 0f), -20);
                            sr.color = new Color(0.85f, 0.9f, 0.85f);
                        }
                        break;
                    case 'P':
                        start = new Vector3(cellBottom.x, y + 1f, 0f);
                        break;
                    case 'G':
                        goalPos = cellBottom;
                        break;
                    case 'C':
                        GameObject cpObj = CreateSign("Checkpoint" + (++checks), PackSprite("Table1"), cellBottom);
                        cpObj.transform.SetParent(checkpoints, true);
                        var cp = cpObj.AddComponent<Checkpoint>();
                        SetField(cp, "spriteRenderer", cpObj.GetComponent<SpriteRenderer>());
                        SetField(cp, "activeSprite", PackSprite("Table2"));
                        break;
                    case 'B':
                        MapPatrolEnemy("Beetle" + (++beetles), cellBottom, "Cowboy_beetle_-_Chondropyga_dorsalis.jpg",
                            new Color(0.35f, 0.22f, 0.12f), true, enemies, enemyLayer, groundMask);
                        break;
                    case 'H':
                        MapPatrolEnemy("Hedgehog" + (++hedgehogs), cellBottom, "Igel.jpg",
                            new Color(0.55f, 0.55f, 0.6f), false, enemies, enemyLayer, groundMask);
                        break;
                    case 'W':
                        MapFlyingEnemy("Wasp" + (++wasps), new Vector2(cellBottom.x, y + 0.5f), new Vector2(4f, 0f), enemies, enemyLayer);
                        break;
                    case 'V':
                        MapFlyingEnemy("Wasp" + (++wasps), new Vector2(cellBottom.x, y + 0.5f), new Vector2(0f, 3f), enemies, enemyLayer);
                        break;
                }
            }
        }

        // ---- ground: tiles, layer, merged collider
        groundMap.gameObject.layer = groundLayer;
        PaintGround(groundMap, cells, MapFillDepth);
        var tmCol = groundMap.gameObject.AddComponent<TilemapCollider2D>();
        tmCol.usedByComposite = true;
        groundMap.gameObject.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
        groundMap.gameObject.AddComponent<CompositeCollider2D>().geometryType = CompositeCollider2D.GeometryType.Polygons;

        var spikeCol = spikeMap.gameObject.AddComponent<TilemapCollider2D>();
        spikeCol.isTrigger = true;
        spikeMap.gameObject.AddComponent<KillZone>();

        // ---- player, camera, background
        GameObject startPoint = new GameObject("StartPoint");
        startPoint.transform.position = start;
        GameObject player = MapPlayer(start, groundMask);

        Camera cam = CreateCamera(new Vector3(start.x + 3f, 3f, -10f));
        cam.gameObject.AddComponent<CameraFollow>().target = player.transform;
        CreateBackground(cam, 1f, Mathf.CeilToInt((width + 80f) / 16f));

        // ---- goal, kill zone, level manager
        GameObject goal = CreateSign("Goal", PackSprite("Table2"), goalPos);
        goal.transform.localScale = new Vector3(1.5f, 1.5f, 1f);
        goal.AddComponent<LevelGoal>();

        GameObject killZone = new GameObject("KillZone (bottom)");
        killZone.transform.position = new Vector3(width / 2f, -15f, 0f);
        var kz = killZone.AddComponent<BoxCollider2D>();
        kz.isTrigger = true;
        kz.size = new Vector2(width + 100f, 4f);
        killZone.AddComponent<KillZone>();

        var lm = new GameObject("LevelManager").AddComponent<LevelManager>();
        SetField(lm, "player", player.transform);
        SetField(lm, "startPoint", startPoint.transform);
        SetField(lm, "nextSceneName", nextScene);

        EditorSceneManager.SaveScene(scene, ScenesPath + sceneName + ".unity");
    }

    // Makes an existing level's goal load the next scene in Build Settings, without changing anything else in it.
    static void LinkToNextLevel(string sceneName)
    {
        string path = ScenesPath + sceneName + ".unity";
        if (!System.IO.File.Exists(path)) return;
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        var lm = Object.FindObjectOfType<LevelManager>();
        if (lm == null) return;
        SetField(lm, "nextSceneName", "");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    // Loads one of the team's images from Assets/Art/Placeholder, or null if it isn't there.
    static Sprite ArtSprite(string fileName) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + fileName);

    static GameObject MapPlayer(Vector3 position, int groundMask)
    {
        GameObject player = new GameObject("Player (placeholder)");
        player.tag = "Player";
        player.transform.position = position;

        var sr = player.AddComponent<SpriteRenderer>();
        Sprite art = ArtSprite("FVD011A.TIF");
        sr.sprite = art != null ? art : PlaceholderSprite();
        if (art == null) sr.color = new Color(0.82f, 0.68f, 0.5f);
        sr.sortingOrder = 10;
        // Same size and facing as the player Searunner4 set up in Level 0.
        player.transform.localScale = new Vector3(art != null ? -0.9f : 0.9f, 1.2f, 1f);

        var rb = player.AddComponent<Rigidbody2D>();
        rb.gravityScale = 3f;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.sharedMaterial = NoFrictionMaterial();
        player.AddComponent<BoxCollider2D>().size = Vector2.one; // 0.9 x 1.2 in the world, like Level 0

        player.AddComponent<PlaceholderPlayer>().groundLayer = groundMask;
        return player;
    }

    static void MapPatrolEnemy(string name, Vector2 groundPos, string artFile, Color fallbackColor, bool stompable,
        Transform parent, int layer, int groundMask)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = layer;
        go.transform.localScale = new Vector3(1f, 0.7f, 1f);

        var sr = go.AddComponent<SpriteRenderer>();
        Sprite art = ArtSprite(artFile);
        sr.sprite = art != null ? art : PlaceholderSprite();
        sr.color = art != null ? Color.white : fallbackColor;
        sr.sortingOrder = 5;

        var box = go.AddComponent<BoxCollider2D>(); // sized to the picture
        float halfHeight = box.size.y * 0.5f * 0.7f;
        go.transform.position = new Vector3(groundPos.x, groundPos.y + halfHeight + 0.05f, 0f);

        var rb = go.AddComponent<Rigidbody2D>();
        rb.gravityScale = 3f;
        rb.freezeRotation = true;
        rb.mass = 5f;

        // Ground check just past the front edge of the body, at foot level.
        GameObject check = new GameObject("GroundCheck");
        check.transform.SetParent(go.transform, false);
        check.transform.localPosition = new Vector3(box.size.x * 0.5f + 0.05f, -box.size.y * 0.5f + 0.1f, 0f);

        var enemy = go.AddComponent<PatrolEnemy>();
        SetField(enemy, "groundCheck", check.transform);
        SetMask(enemy, "groundLayer", groundMask);
        SetBool(enemy, "canBeStomped", stompable);
    }

    static void MapFlyingEnemy(string name, Vector2 pos, Vector2 travel, Transform parent, int layer)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = layer;
        go.transform.position = pos;
        go.transform.localScale = new Vector3(0.8f, 0.6f, 1f);

        var sr = go.AddComponent<SpriteRenderer>();
        Sprite art = ArtSprite("Ichneumon_wasp_(Megarhyssa_macrurus_lunato)_(7686081848) (1).jpg");
        sr.sprite = art != null ? art : PlaceholderSprite();
        sr.color = art != null ? Color.white : new Color(1f, 0.85f, 0.2f);
        sr.sortingOrder = 5;

        go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        go.AddComponent<BoxCollider2D>();

        var enemy = go.AddComponent<FlyingEnemy>();
        var so = new SerializedObject(enemy);
        so.FindProperty("travelOffset").vector2Value = travel;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================================================================ LEVEL MAPS

    // Level 1 – Meadow's Edge: gentle start, beetles, first spike patches,
    // and an optional thin platform above the beetle after the checkpoint.
    static readonly string[] Level1Map =
    {
        "............................................................................................................................",
        "............................................................................................................................",
        "............................................................................................................................",
        "###.......................................................................................................................##",
        "###.......................................................................................................................##",
        "###.......................................................................................................................##",
        "###.......................................................................................................................##",
        "###.......................................................................................................................##",
        "###.......................................................................................................................##",
        "###...................................................########............................................................##",
        "###.......................................................................................*...T...........................##",
        "###........................................*........C......B...*.......................##########.........................##",
        "###......................................######....##############.....T...^^...B.*.##############.........................##",
        "###...P...T...*....*........*....B...T...######.^^.##############...#############################......B..^^..T.*...G.....##",
        "#######################...#######################################...#############################...########################",
        "#######################...#######################################...#############################...########################",
        "#######################...#######################################...#############################...########################",
        "#######################...#######################################...#############################...########################",
    };

    // Level 2 – Mushroom Hollow: up-and-down platforming over bottomless pits with wasps.
    // After the second checkpoint there's a 7-wide gap: sprint across it, stomp the wasp,
    // or take the safe stepping stone below.
    static readonly string[] Level2Map =
    {
        "........................................................................................................................................................................",
        "........................................................................................................................................................................",
        "........................................................................................................................................................................",
        "###...................................................................................................................................................................##",
        "###...................................................................................................................................................................##",
        "###...................................................................................................................................................................##",
        "###.....................................................W.............................................................................................................##",
        "###............................................................W......................................................................................................##",
        "###........................................................................................................................####.......................................##",
        "###........................................................####............................................................####.......................................##",
        "###........................................................####......................................................####.............................................##",
        "###.................................................####..........####.....................W.........................####V............................................##",
        "###...................###...........................####..........####.........................................####...................................................##",
        "###...................###....B...............####........................####...C....*.T..........*...H...*....####V..................................................##",
        "###............####...###..#####.............####........................####..##########.......#############.....................C...T..B...*..B.....................##",
        "###..P...T.....####...###..#####.....C..*......................................##########.......#############...................#####################....*.^^....G....##",
        "#############..####...###..#####...########....................................##########..###..#############...................#####################..#################",
        "#############..####...###..#####...########....................................##########..###..#############...................#####################..#################",
        "#############..####...###..#####...########....................................##########.......#############...................#####################..#################",
        "#############..####...###..#####...########....................................##########.......#############...................#####################..#################",
    };

    // Level 3 – Thornwood: dense spikes and mixed beetles/hedgehogs. After the first checkpoint,
    // pick the treetop route (platforms + wasps) or the ground route (spikes + hedgehogs),
    // then cross narrow pillars over a bottomless pit.
    static readonly string[] Level3Map =
    {
        "........................................................................................................................................................................................",
        "........................................................................................................................................................................................",
        "........................................................................................................................................................................................",
        "###...................................................................................................................................................................................##",
        "###...................................................................................................................................................................................##",
        "###...................................................................................................................................................................................##",
        "###..................................................................................W.............W..................................................................................##",
        "###...................................................................................................................................................................................##",
        "###...................................................................................................................................................................................##",
        "###....................................................................................####...####....................................................................................##",
        "###.............................................................................####...####...####...####...................................V.........................................##",
        "###.............................................................................####.................####.............................................................................##",
        "###......................................................................####...............................####......................................................................##",
        "###......................................................................####...............................####..............................##......................................##",
        "###.............................................................C...T...............................................................##........##......B.....H.........................##",
        "###................................B.....H.....................########.............................................C....*.....##...##...##...##...##############.....................##",
        "###............................##############.......^^...^^^*..########............................................##########..##...##...##...##...##############.....................##",
        "###..P...T.......^^....^^^..*..##############....######################...^^^..H..^^^....^^^..B...H...^^^....^^....##########..##...##...##...##...##################*.^^.T.^^...G....##",
        "#############################################....############################################################################..##...##...##...##...#####################################",
        "#############################################....############################################################################..##...##...##...##...#####################################",
        "#############################################....############################################################################..##...##...##...##...#####################################",
        "#############################################....############################################################################..##...##...##...##...#####################################",
    };

    // Level 4 – Forest Exit: the finale. Warm-up, then a treetop route (thin platforms + wasps) or a
    // ground route (spikes, pits, enemies), a pillar climb with wasps, and a final sprint to the exit.
    static readonly string[] Level4Map =
    {
        "......................................................................................................................................................................................................................",
        "......................................................................................................................................................................................................................",
        "......................................................................................................................................................................................................................",
        "###.................................................................................................................................................................................................................##",
        "###.................................................................................................................................................................................................................##",
        "###.................................................................................................................................................................................................................##",
        "###.................................................................................................................................................................................................................##",
        "###.............................................................................W...................................................................................................................................##",
        "###.............................................................W...............................W...................................................................................................................##",
        "###.....................................................................................................................................V...........................................................................##",
        "###.......................................................................................................................................###......B................................................................##",
        "###...............................................................................................................................V.......###...#######.............................................................##",
        "###........................................................................#####...#####............................................###...###.......................................................................##",
        "###........................................................#####...#####...................#####............................V.......###...###.......................................................................##",
        "###................................................#####...........................................#####......................###...###...###.......................................................................##",
        "###...........................................................................................................................###...###...###.......................................................................##",
        "###......................................C....T.............................................................C....*.T....###...###...###...###.......................................................................##",
        "###...............................*.....#########..........................................................##########...###...###...###...###..............C..*.....................................................##",
        "###............................######...#########..........................................................##########...###...###...###...###.............#######...................................................##",
        "###..P....T..*.......^^..B.....######...#########...^^...H...^^.......B...^^..H..........^^..B...H...^^....##########...###...###...###...###.............#######.....^^..H...^^T..B...^^...B...T...FFFFFF.*.G..*...##",
        "###############...##########...######...#########################...###############...###############################...###...###...###...###.............#######..###################################################",
        "###############...##########...######...#########################...###############...###############################...###...###...###...###.............#######..###################################################",
        "###############...##########...######...#########################...###############...###############################...###...###...###...###.............#######..###################################################",
        "###############...##########...######...#########################...###############...###############################...###...###...###...###.............#######..###################################################",
    };
}
