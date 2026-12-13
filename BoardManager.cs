// BoardManager.cs — 盤・駒・合法手マーカー・持ち駒置き場の3D生成と表示更新 (v3: 真の9x9x9)
// 座標: 内部 x=0..8 (筋), y=0..8 (高さ1..9、0が一番下), z=0..8 (段)。
// 729マスすべて別マス。(5,1,7) と (5,2,7) は違うマス。
// y=1 は実線の盤、y=2〜9 は半透明の層グリッド。駒は自分の y の高さに置く。
using UnityEngine;
using System.Collections.Generic;

public class BoardManager : MonoBehaviour
{
    public const float Cell = 1f;
    public const float HeightStep = 0.55f; // 高さ1あたりのワールドY
    [System.NonSerialized]
    public ShogiLogic logic;

    GameObject boardRoot;
    Dictionary<string, PieceView> pieceViews = new Dictionary<string, PieceView>();
    List<GameObject> markers = new List<GameObject>();
    List<PieceView> handViews = new List<PieceView>();
    GameObject selectedRing;
    PieceView selectedView;

    Mesh pieceMesh;
    Material woodMat, woodDarkMat, lineMat, pieceMatSente, pieceMatGote;
    Material markerMat, captureMat, selectMat, sensorMat;
    List<GameObject> sensorMarkers = new List<GameObject>();
    Material layerLineMat, layerPlaneMat;
    int visibleHeight = -1; // -1 = 全層表示、0..8 = その高さだけ表示
    List<GameObject>[] layerGroups = new List<GameObject>[9];

    public System.Action<PieceView> onPieceClicked;
    public System.Action<PieceKind, int> onHandClicked;

    static string Key(int x, int y, int z) { return x + "," + y + "," + z; }

    void Awake()
    {
        for (int i = 0; i < 9; i++) layerGroups[i] = new List<GameObject>();
        pieceMesh = PieceView.CreatePieceMesh();
        woodMat = MakeMat(new Color(0.78f, 0.58f, 0.32f));
        woodMat.mainTexture = MakeWoodTexture();
        woodDarkMat = MakeMat(new Color(0.5f, 0.34f, 0.16f));
        woodDarkMat.mainTexture = MakeWoodTexture();
        lineMat = MakeMat(new Color(0.15f, 0.10f, 0.05f));
        pieceMatSente = MakeMat(new Color(0.88f, 0.72f, 0.48f));
        pieceMatSente.SetFloat("_Glossiness", 0.3f);
        pieceMatGote = MakeMat(new Color(0.88f, 0.72f, 0.48f));
        pieceMatGote.SetFloat("_Glossiness", 0.3f);
        markerMat = MakeTransparent(new Color(0.2f, 0.8f, 0.3f, 0.55f));
        captureMat = MakeTransparent(new Color(0.9f, 0.25f, 0.2f, 0.55f));
        selectMat = MakeTransparent(new Color(1f, 0.85f, 0.2f, 0.6f));
        sensorMat = MakeTransparent(new Color(0.2f, 0.85f, 1f, 0.5f));
        layerLineMat = MakeTransparent(new Color(1f, 0.95f, 0.8f, 0.22f));
        layerPlaneMat = MakeTransparent(new Color(0.9f, 0.8f, 0.55f, 0.045f));
        BuildBoard();
        BuildHandTrays();
        BuildCoordLabels();
        selectedRing = CreateMarker(selectMat, 0.55f);
        selectedRing.SetActive(false);
    }

    Material MakeMat(Color c)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        m.SetFloat("_Glossiness", 0.25f);
        return m;
    }
    Material MakeTransparent(Color c)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        m.SetFloat("_Mode", 3f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        return m;
    }

    // 木目調テクスチャをコード生成する (外部アセット不要)。
    Texture2D MakeWoodTexture()
    {
        int w = 256, h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        var cols = new Color[w * h];
        for (int yy = 0; yy < h; yy++)
        {
            for (int xx = 0; xx < w; xx++)
            {
                float u = xx / (float)w, v = yy / (float)h;
                float grain = Mathf.Sin((v * 26f + Mathf.Sin(u * 40f) * 1.5f + Mathf.Sin(u * 7f + v * 13f) * 2.2f) * Mathf.PI);
                float g = 0.5f + 0.5f * grain;
                float n = Mathf.PerlinNoise(u * 9f, v * 9f) * 0.5f + Mathf.PerlinNoise(u * 23f, v * 5f) * 0.5f;
                float shade = 0.86f + 0.14f * g * 0.7f + (n - 0.5f) * 0.12f;
                if (g > 0.93f) shade *= 0.82f;
                cols[yy * w + xx] = new Color(shade, shade * 0.94f, shade * 0.88f);
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    public static float HeightToWorldY(int y) { return Mathf.Clamp(y, 0, 8) * HeightStep; }

    // 内部座標 (x,y,z) → ワールド座標。y=0 (高さ1) が盤面 y=0。
    public static Vector3 BoardToWorld(int x, int y, int z)
    {
        return new Vector3(x - 4f, HeightToWorldY(y), z - 4f);
    }
    // ワールド座標から (x,z) へ。y (高さ) はワールドYから決めない (UIの高さセレクタ/座標入力で決める)。
    public static bool WorldToBoard(Vector3 p, out int x, out int z)
    {
        x = Mathf.RoundToInt(p.x + 4f);
        z = Mathf.RoundToInt(p.z + 4f);
        return x >= 0 && x < 9 && z >= 0 && z < 9;
    }
    // ワールドYから一番近い高さ (内部 y 0..8) を推定する。主にレイキャスト補助用。
    public static int WorldToHeight(Vector3 p)
    {
        return Mathf.Clamp(Mathf.RoundToInt(p.y / HeightStep), 0, 8);
    }

    void BuildBoard()
    {
        boardRoot = new GameObject("Board");
        boardRoot.transform.SetParent(transform, false);
        // 盤本体 (上面 y=0。高さ1の層)
        var baseGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        baseGo.name = "BoardBase";
        baseGo.transform.SetParent(boardRoot.transform, false);
        baseGo.transform.localPosition = new Vector3(0, -0.16f, 0);
        baseGo.transform.localScale = new Vector3(10.4f, 0.32f, 10.4f);
        baseGo.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
        // 盤面 (少し明るい板)
        var topGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        topGo.name = "BoardTop";
        topGo.transform.SetParent(boardRoot.transform, false);
        topGo.transform.localPosition = new Vector3(0, -0.01f, 0);
        topGo.transform.localScale = new Vector3(9.6f, 0.04f, 9.6f);
        topGo.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
        // 高さ1の層のマス目線 (縦横10本ずつ、実線)
        BuildGridLayer(0, lineMat, 0.035f);
        // 高さ2〜9の層: 半透明の面 + 半透明のグリッド線
        for (int y = 1; y < 9; y++)
        {
            float wy = HeightToWorldY(y);
            var plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plane.name = "LayerPlane" + (y + 1);
            plane.transform.SetParent(boardRoot.transform, false);
            plane.transform.localPosition = new Vector3(0, wy - 0.01f, 0);
            plane.transform.localScale = new Vector3(9.6f, 0.02f, 9.6f);
            plane.GetComponent<MeshRenderer>().sharedMaterial = layerPlaneMat;
            layerGroups[y].Add(plane);
            var col = plane.GetComponent<Collider>();
            if (col != null) Destroy(col);
            BuildGridLayer(y, layerLineMat, 0.03f);
        }
        // 星 (交点の目印): 4箇所 (高さ1の層)
        int[] star = { 2, 5 };
        foreach (int sx in star) foreach (int sz in star)
        {
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Star";
            dot.transform.SetParent(boardRoot.transform, false);
            dot.transform.localPosition = new Vector3(sx - 3.5f, 0.02f, sz - 3.5f);
            dot.transform.localScale = new Vector3(0.14f, 0.04f, 0.14f);
            dot.GetComponent<MeshRenderer>().sharedMaterial = lineMat;
            layerGroups[0].Add(dot);
        }
        // 枠
        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "BoardFrame";
        frame.transform.SetParent(boardRoot.transform, false);
        frame.transform.localPosition = new Vector3(0, -0.30f, 0);
        frame.transform.localScale = new Vector3(10.6f, 0.16f, 10.6f);
        frame.GetComponent<MeshRenderer>().sharedMaterial = woodDarkMat;
        // 層を支える4本の柱 (角): 9層の立体感を出す
        float[] cx = { -4.9f, 4.9f };
        float[] cz = { -4.9f, 4.9f };
        foreach (float px in cx) foreach (float pz in cz)
        {
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "Pillar";
            pillar.transform.SetParent(boardRoot.transform, false);
            pillar.transform.localPosition = new Vector3(px, HeightToWorldY(8) / 2f, pz);
            pillar.transform.localScale = new Vector3(0.12f, HeightToWorldY(8) / 2f + 0.1f, 0.12f);
            pillar.GetComponent<MeshRenderer>().sharedMaterial = woodDarkMat;
        }
    }

    // 1層分のグリッド線 (縦横10本ずつ)
    void BuildGridLayer(int y, Material mat, float thickness)
    {
        float wy = HeightToWorldY(y);
        for (int i = 0; i <= 9; i++)
        {
            float pos = i - 4.5f;
            var v = GameObject.CreatePrimitive(PrimitiveType.Cube);
            v.name = "GridV" + y + "_" + i;
            v.transform.SetParent(boardRoot.transform, false);
            v.transform.localPosition = new Vector3(pos, wy + 0.015f, 0);
            v.transform.localScale = new Vector3(thickness, 0.01f, 9f);
            v.GetComponent<MeshRenderer>().sharedMaterial = mat;
            layerGroups[y].Add(v);
            var col = v.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var h = GameObject.CreatePrimitive(PrimitiveType.Cube);
            h.name = "GridH" + y + "_" + i;
            h.transform.SetParent(boardRoot.transform, false);
            h.transform.localPosition = new Vector3(0, wy + 0.015f, pos);
            h.transform.localScale = new Vector3(9f, 0.01f, thickness);
            h.GetComponent<MeshRenderer>().sharedMaterial = mat;
            layerGroups[y].Add(h);
            var col2 = h.GetComponent<Collider>();
            if (col2 != null) Destroy(col2);
        }
    }

    void BuildHandTrays()
    {
        // 先手の駒台: 右側 (+X)、後手の駒台: 左側 (-X)
        CreateTray(new Vector3(6.6f, 0, 0), "SenteTray");
        CreateTray(new Vector3(-6.6f, 0, 0), "GoteTray");
    }
    void CreateTray(Vector3 pos, string name)
    {
        var tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tray.name = name;
        tray.transform.SetParent(transform, false);
        tray.transform.localPosition = new Vector3(pos.x, -0.12f, pos.z);
        tray.transform.localScale = new Vector3(2.4f, 0.24f, 9.6f);
        tray.GetComponent<MeshRenderer>().sharedMaterial = woodDarkMat;
        var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = name + "Top";
        top.transform.SetParent(transform, false);
        top.transform.localPosition = new Vector3(pos.x, -0.01f, pos.z);
        top.transform.localScale = new Vector3(2.0f, 0.04f, 9.2f);
        top.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
    }

    // 盤の端に座標ラベルを付ける: 筋 1〜9 (手前側) と段 1〜9 (右側) と高さ 1〜9 (右前の柱)。
    void BuildCoordLabels()
    {
        var font = PieceView.JapaneseFont();
        // 筋ラベル (x=0..8 → 筋1..9): 先手側の手前 (z=+5.1) に並べる
        for (int x = 0; x < 9; x++)
        {
            var go = new GameObject("Suji_" + (x + 1));
            go.transform.SetParent(boardRoot.transform, false);
            go.transform.localPosition = new Vector3(x - 4f, 0.03f, 5.05f);
            go.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = (x + 1).ToString();
            tm.fontSize = 42;
            tm.characterSize = 0.014f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(0.95f, 0.9f, 0.75f);
        }
        // 段ラベル (z=0..8 → 段1..9): 右側 (x=+5.1) に並べる
        for (int z = 0; z < 9; z++)
        {
            var go = new GameObject("Dan_" + (z + 1));
            go.transform.SetParent(boardRoot.transform, false);
            go.transform.localPosition = new Vector3(5.05f, 0.03f, z - 4f);
            go.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = (z + 1).ToString();
            tm.fontSize = 42;
            tm.characterSize = 0.014f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(0.95f, 0.9f, 0.75f);
        }
        // 高さラベル (y=0..8 → 高さ1..9): 右前の柱の横に縦に並べる
        for (int y = 0; y < 9; y++)
        {
            var go = new GameObject("Height_" + (y + 1));
            go.transform.SetParent(boardRoot.transform, false);
            go.transform.localPosition = new Vector3(5.35f, HeightToWorldY(y) + 0.1f, 5.35f);
            go.transform.localRotation = Quaternion.Euler(0, 45f, 0);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = (y + 1).ToString();
            tm.fontSize = 42;
            tm.characterSize = 0.014f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(0.95f, 0.9f, 0.75f);
        }
    }

    GameObject CreateMarker(Material mat, float size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Marker";
        go.transform.SetParent(transform, false);
        go.transform.localScale = new Vector3(size, 0.05f, size);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col); // マーカーはクリックを邪魔しない
        go.SetActive(false);
        markers.Add(go);
        return go;
    }

    // ---- 駒の表示更新 ----
    public void RefreshAll()
    {
        if (logic == null) return;
        var seen = new HashSet<string>();
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++)
        {
            Piece p = logic.board[x, y, z];
            if (p.IsEmpty) continue;
            string k = Key(x, y, z);
            seen.Add(k);
            PieceView pv;
            if (!pieceViews.TryGetValue(k, out pv))
            {
                var go = new GameObject("Piece_" + k);
                go.transform.SetParent(transform, false);
                pv = go.AddComponent<PieceView>();
                var col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(0.9f, 0.5f, 0.95f);
                col.center = new Vector3(0, 0.12f, 0);
                pieceViews[k] = pv;
            }
            pv.boardX = x; pv.boardY = y; pv.boardZ = z; pv.isHandPiece = false;
            pv.transform.localPosition = BoardToWorld(x, y, z);
            pv.Setup(p.kind, p.owner, p.owner == ShogiLogic.Sente ? pieceMatSente : pieceMatGote, pieceMesh);
        }
        // 消えた駒を除去
        var dead = new List<string>();
        foreach (var kv in pieceViews) if (!seen.Contains(kv.Key)) dead.Add(kv.Key);
        foreach (var k in dead) { Destroy(pieceViews[k].gameObject); pieceViews.Remove(k); }
        RefreshHands();
        SetVisibleHeight(visibleHeight); // 高さフィルタを再適用
    }

    // 高さ表示フィルタ: y = 内部 0..8 (高さ1..9)、-1 = 全層表示。
    // 選んだ高さの層グリッドとその高さの駒だけを表示し、他を隠す。持ち駒は常に表示。
    public void SetVisibleHeight(int y)
    {
        visibleHeight = y;
        for (int ly = 0; ly < 9; ly++)
        {
            bool show = y < 0 || ly == y;
            foreach (var go in layerGroups[ly]) if (go != null) go.SetActive(show);
        }
        foreach (var kv in pieceViews)
            kv.Value.gameObject.SetActive(y < 0 || kv.Value.boardY == y);
    }

    void RefreshHands()
    {
        foreach (var hv in handViews) if (hv != null) Destroy(hv.gameObject);
        handViews.Clear();
        if (logic == null) return;
        PieceKind[] kinds = { PieceKind.Fu, PieceKind.Kyo, PieceKind.Kei, PieceKind.Gin, PieceKind.Kin, PieceKind.Kaku, PieceKind.Hisha };
        for (int owner = 0; owner < 2; owner++)
        {
            float trayX = owner == ShogiLogic.Sente ? 6.6f : -6.6f;
            int slot = 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                int count = logic.hands[owner, i];
                if (count <= 0) continue;
                var go = new GameObject("Hand_" + owner + "_" + kinds[i]);
                go.transform.SetParent(transform, false);
                float z = -4f + slot * 1.15f;
                go.transform.localPosition = new Vector3(trayX, 0.02f, z);
                var pv = go.AddComponent<PieceView>();
                var col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(0.9f, 0.5f, 0.95f);
                col.center = new Vector3(0, 0.12f, 0);
                pv.boardX = -1; pv.boardY = -1; pv.boardZ = -1;
                pv.SetupHand(kinds[i], owner, owner == ShogiLogic.Sente ? pieceMatSente : pieceMatGote, pieceMesh, count);
                handViews.Add(pv);
                slot++;
            }
        }
    }

    // ---- マーカー ----
    // マーカーは行き先の (x,y,z) の高さに置く。
    public void ShowMarkers(List<ShogiMove> moves, int selX, int selY, int selZ)
    {
        ClearMarkers();
        if (selX >= 0)
        {
            selectedRing.SetActive(true);
            selectedRing.transform.localPosition = BoardToWorld(selX, selY, selZ) + new Vector3(0, 0.03f, 0);
        }
        if (moves == null) return;
        foreach (var m in moves)
        {
            if (visibleHeight >= 0 && m.toY != visibleHeight) continue; // 隠している層のマーカーは出さない
            bool isCapture = !m.isDrop && !logic.board[m.toX, m.toY, m.toZ].IsEmpty;
            var mk = CreateMarker(isCapture ? captureMat : markerMat, isCapture ? 0.85f : 0.6f);
            mk.SetActive(true);
            mk.transform.localPosition = BoardToWorld(m.toX, m.toY, m.toZ) + new Vector3(0, 0.03f, 0);
        }
    }
    public void ShowDropMarkers(List<ShogiMove> moves)
    {
        ClearMarkers();
        if (moves == null) return;
        foreach (var m in moves)
        {
            if (visibleHeight >= 0 && m.toY != visibleHeight) continue; // 隠している層のマーカーは出さない
            var mk = CreateMarker(markerMat, 0.6f);
            mk.SetActive(true);
            mk.transform.localPosition = BoardToWorld(m.toX, m.toY, m.toZ) + new Vector3(0, 0.03f, 0);
        }
    }
    public void ClearMarkers()
    {
        foreach (var mk in markers) if (mk != null) Destroy(mk);
        markers.Clear();
        if (selectedRing != null) Destroy(selectedRing);
        selectedRing = CreateMarker(selectMat, 0.55f);
        selectedRing.SetActive(false);
        markers.Remove(selectedRing);
        if (selectedView != null) { selectedView.SetHighlighted(false); selectedView = null; }
    }

    // 選択中の駒をハイライトする (リング黄色 + 少し大きく)
    public void HighlightPiece(int x, int y, int z)
    {
        if (selectedView != null) selectedView.SetHighlighted(false);
        selectedView = GetPieceViewAt(x, y, z);
        if (selectedView != null) selectedView.SetHighlighted(true);
    }

    // ---- Arduinoセンサ表示 ----
    // sensor[x,y,z] (内部0..8) が true のマスに水色の丸を出す。
    // 合法手マーカーとは別管理なので、駒を選んでも消えない。
    public void ShowSensorState(bool[,,] sensor)
    {
        int idx = 0;
        for (int y = 0; y < 9; y++)
        {
            if (visibleHeight >= 0 && y != visibleHeight) continue; // 隠している層は出さない
            for (int z = 0; z < 9; z++)
                for (int x = 0; x < 9; x++)
                {
                    if (!sensor[x, y, z]) continue;
                    GameObject mk;
                    if (idx < sensorMarkers.Count)
                    {
                        mk = sensorMarkers[idx];
                    }
                    else
                    {
                        mk = CreateSensorMarker();
                        sensorMarkers.Add(mk);
                    }
                    mk.SetActive(true);
                    mk.transform.localPosition = BoardToWorld(x, y, z) + new Vector3(0, 0.06f, 0);
                    idx++;
                }
        }
        for (int i = idx; i < sensorMarkers.Count; i++)
            sensorMarkers[i].SetActive(false);
    }

    public void ClearSensorState()
    {
        foreach (var mk in sensorMarkers) if (mk != null) mk.SetActive(false);
    }

    GameObject CreateSensorMarker()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "SensorMarker";
        go.transform.SetParent(transform, false);
        go.transform.localScale = new Vector3(0.85f, 0.05f, 0.85f);
        go.GetComponent<MeshRenderer>().sharedMaterial = sensorMat;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col); // クリックを邪魔しない
        go.SetActive(false);
        return go;
    }

    public PieceView GetPieceViewAt(int x, int y, int z)
    {
        PieceView pv;
        pieceViews.TryGetValue(Key(x, y, z), out pv);
        return pv;
    }
}
