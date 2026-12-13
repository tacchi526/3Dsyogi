// PieceView.cs — 3D駒1個の見た目。面取りのある将棋駒形メッシュをコード生成し、
// 上面に大きな漢字を表示する。台座リングの色で先手(青)/後手(赤)を区別する。
// 漢字は画像 (Resources/Kanji/*.png) を上面に貼る方式。OS フォントに依存しないので必ず表示される。
using UnityEngine;
using System.Collections.Generic;

public class PieceView : MonoBehaviour
{
    public int boardX = -1, boardY = -1, boardZ = -1; // 盤上の位置 (-1 = 持ち駒)。y=高さ、z=段。
    public PieceKind kind = PieceKind.Empty;
    public int owner = 0;
    public bool isHandPiece = false; // 持ち駒表示用
    public PieceKind handKind = PieceKind.Empty;

    GameObject kanjiQuad;
    MeshRenderer kanjiRend;
    MeshRenderer rend;
    static Dictionary<string, Texture2D> kanjiTexCache = new Dictionary<string, Texture2D>();
    static Dictionary<string, Material> kanjiMatCache = new Dictionary<string, Material>();
    GameObject ringGo;
    MeshRenderer ringRend;
    Material ringMatInstance;
    static Font cachedFont;
    static Material ringSenteMat, ringGoteMat;

    public static Font JapaneseFont()
    {
        if (cachedFont != null) return cachedFont;
        // Windows の日本語フォントを優先 (Unity 6 / Windows)。無ければ Arial。
        try
        {
            var f = Font.CreateDynamicFontFromOSFont(new string[] { "Yu Gothic", "Yu Gothic UI", "Meiryo", "BIZ UDPGothic", "MS Gothic", "Arial Unicode MS", "Yu Mincho" }, 48);
            if (f != null)
            {
                // 漢字をフォントのテクスチャにあらかじめ入れておく (表示されない対策)
                try { f.RequestCharactersInTexture("歩香桂銀金角飛玉王と馬竜成123456789", 80); } catch (System.Exception) { }
                cachedFont = f; return f;
            }
        }
        catch (System.Exception) { }
        cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return cachedFont;
    }

    static Material RingMaterial(int own)
    {
        if (own == ShogiLogic.Sente)
        {
            if (ringSenteMat == null)
            {
                ringSenteMat = new Material(Shader.Find("Standard"));
                ringSenteMat.color = new Color(0.15f, 0.45f, 0.95f); // 先手=青
                ringSenteMat.SetFloat("_Glossiness", 0.4f);
            }
            return ringSenteMat;
        }
        if (ringGoteMat == null)
        {
            ringGoteMat = new Material(Shader.Find("Standard"));
            ringGoteMat.color = new Color(0.9f, 0.2f, 0.18f); // 後手=赤
            ringGoteMat.SetFloat("_Glossiness", 0.4f);
        }
        return ringGoteMat;
    }

    // 面取りのある将棋駒形メッシュを生成する。
    // 平面図は五角形だが、底面→中段→上面と3段にすぼませ、角を丸めたような
    // 柔らかい駒形にする。先端は -z 方向 (先手の進行方向)。
    public static Mesh CreatePieceMesh()
    {
        Vector3[] outline = new Vector3[]
        {
            new Vector3(-0.42f, 0, 0.45f),  // 後左
            new Vector3(0.42f, 0, 0.45f),   // 後右
            new Vector3(0.42f, 0, -0.10f),  // 右中
            new Vector3(0f, 0, -0.48f),     // 先端
            new Vector3(-0.42f, 0, -0.10f), // 左中
        };
        // 3段のリング: 底 (y=0, 幅1.00) → 中 (y=0.10, 幅0.95) → 上 (y=0.20, 幅0.84)
        // 段差が面取りになり、上面が少しすぼまった駒らしい形になる。
        float[] heights = { 0f, 0.10f, 0.20f };
        float[] scales = { 1.00f, 0.95f, 0.84f };
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        for (int r = 0; r < 3; r++)
            for (int i = 0; i < 5; i++)
                verts.Add(new Vector3(outline[i].x * scales[r], heights[r], outline[i].z * scales[r]));
        // 底面 (下向き)
        for (int i = 1; i < 4; i++) { tris.Add(0); tris.Add(i + 1); tris.Add(i); }
        // 上面 (上向き)
        int top = 10;
        for (int i = 1; i < 4; i++) { tris.Add(top); tris.Add(top + i); tris.Add(top + i + 1); }
        // 側面 (リング間を四角形でつなぐ)
        for (int r = 0; r < 2; r++)
        {
            int a = r * 5, b = (r + 1) * 5;
            for (int i = 0; i < 5; i++)
            {
                int j = (i + 1) % 5;
                tris.Add(a + i); tris.Add(b + i); tris.Add(b + j);
                tris.Add(a + i); tris.Add(b + j); tris.Add(a + j);
            }
        }
        var mesh = new Mesh();
        mesh.name = "ShogiPieceMesh";
        mesh.vertices = verts.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // 駒を初期化する。material は共有マテリアルを渡すこと。
    public void Setup(PieceKind k, int own, Material mat, Mesh sharedMesh)
    {
        kind = k; owner = own;
        if (rend == null) rend = gameObject.GetComponent<MeshRenderer>();
        if (rend == null) rend = gameObject.AddComponent<MeshRenderer>();
        var filter = gameObject.GetComponent<MeshFilter>();
        if (filter == null) filter = gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh = sharedMesh;
        rend.sharedMaterial = mat;
        // 向き: 先手は先端が -z、後手は 180度回転
        transform.localRotation = Quaternion.Euler(0, own == ShogiLogic.Sente ? 0f : 180f, 0);
        EnsureRing();
        RefreshLabel();
    }

    // 台座リング: 駒の下に敷く薄い円盤。先手=青、後手=赤。
    void EnsureRing()
    {
        if (ringGo == null)
        {
            ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringGo.name = "OwnerRing";
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localPosition = new Vector3(0, 0.015f, 0);
            ringGo.transform.localScale = new Vector3(1.02f, 0.06f, 1.02f);
            var col = ringGo.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ringRend = ringGo.GetComponent<MeshRenderer>();
            ringMatInstance = new Material(Shader.Find("Standard"));
            ringMatInstance.color = RingMaterial(owner).color;
            ringMatInstance.SetFloat("_Glossiness", 0.4f);
            ringRend.sharedMaterial = ringMatInstance;
        }
        else if (ringMatInstance != null)
        {
            ringMatInstance.color = RingMaterial(owner).color;
        }
        // 選択ハイライトが残っていたら戻す
        SetHighlighted(false);
    }

    // 選択中のハイライト: リングを黄色くし、駒を少し大きくする
    public void SetHighlighted(bool on)
    {
        if (ringMatInstance != null)
        {
            ringMatInstance.color = on
                ? new Color(1f, 0.85f, 0.15f)
                : RingMaterial(owner).color;
        }
        transform.localScale = on ? new Vector3(1.08f, 1.12f, 1.08f) : Vector3.one;
    }

    // 駒の上面に漢字を貼る。文字は画像 (Resources/Kanji/*.png) にしてあるので
    // OS フォントに依存せず、必ず表示される。Unlit なのでライトの影響も受けない。
    static string KanjiTextureName(PieceKind k, int own)
    {
        switch (k)
        {
            case PieceKind.Fu: return "fu";
            case PieceKind.Kyo: return "kyo";
            case PieceKind.Kei: return "kei";
            case PieceKind.Gin: return "gin";
            case PieceKind.Kin: return "kin";
            case PieceKind.Kaku: return "kaku";
            case PieceKind.Hisha: return "hisha";
            case PieceKind.King: return own == ShogiLogic.Sente ? "gyoku" : "ou";
            case PieceKind.Tokin: return "tokin";
            case PieceKind.NariKyo: return "narikyo";
            case PieceKind.NariKei: return "narikei";
            case PieceKind.NariGin: return "narigin";
            case PieceKind.Uma: return "uma";
            case PieceKind.Ryu: return "ryu";
            default: return null;
        }
    }

    static Texture2D LoadKanji(string name)
    {
        Texture2D tex;
        if (kanjiTexCache.TryGetValue(name, out tex)) return tex;
        tex = null;
        // 漢字はピクセルデータ (RGBA) でコードに埋め込んである (KanjiPixels.cs)。
        // Unity 6 では Texture2D.LoadImage も ImageConversion も使えないので、
        // 画像のデコードAPIに頼らず SetPixels32 で直接テクスチャを作る。
        string b64;
        if (KanjiPixels.Rgba.TryGetValue(name, out b64))
        {
            try
            {
                byte[] bytes = System.Convert.FromBase64String(b64);
                int w = KanjiPixels.Width(name);
                int h = KanjiPixels.Height;
                if (bytes.Length == w * h * 4)
                {
                    tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    tex.name = name; // new Texture2D の name は空なので、ここで設定しないと
                                     // KanjiMaterial のキャッシュキーが全駒で同じになってしまう
                    Color32[] cols = new Color32[w * h];
                    for (int i = 0; i < cols.Length; i++)
                    {
                        int o = i * 4;
                        cols[i] = new Color32(bytes[o], bytes[o + 1], bytes[o + 2], bytes[o + 3]);
                    }
                    // 左右反転の修正: 駒の上のクアッドに貼ると漢字が左右反転して見えるので、
                    // ピクセルを左右反転させてからテクスチャに入れる。
                    for (int yy = 0; yy < h; yy++)
                    {
                        for (int xx = 0; xx < w / 2; xx++)
                        {
                            int a = yy * w + xx;
                            int b = yy * w + (w - 1 - xx);
                            Color32 t = cols[a]; cols[a] = cols[b]; cols[b] = t;
                        }
                    }
                    tex.SetPixels32(cols);
                    tex.Apply();
                }
            }
            catch (System.Exception) { tex = null; }
        }
        if (tex == null) tex = Resources.Load<Texture2D>("Kanji/" + name); // フォールバック
        kanjiTexCache[name] = tex;
        return tex;
    }

    static Material KanjiMaterial(string name, Texture2D tex, bool promoted)
    {
        // tex.name には頼らない (new Texture2D の name は空)。駒ごとの名前で区別する。
        string key = name + (promoted ? "_red" : "_black");
        Material m;
        if (kanjiMatCache.TryGetValue(key, out m)) return m;
        m = new Material(Shader.Find("Unlit/Transparent"));
        m.mainTexture = tex;
        // 画像の文字は白で描いてあるので、マテリアルの色で黒字/赤字を付ける
        m.color = promoted ? new Color(0.85f, 0.1f, 0.1f) : Color.black;
        kanjiMatCache[key] = m;
        return m;
    }

    public void RefreshLabel()
    {
        string texName = KanjiTextureName(kind, owner);
        if (texName == null) { if (kanjiQuad != null) kanjiQuad.SetActive(false); return; }
        Texture2D tex = LoadKanji(texName);
        if (tex == null) { if (kanjiQuad != null) kanjiQuad.SetActive(false); return; }
        if (kanjiQuad == null)
        {
            kanjiQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            kanjiQuad.name = "Kanji";
            kanjiQuad.transform.SetParent(transform, false);
            kanjiQuad.transform.localPosition = new Vector3(0, 0.26f, 0.02f);
            // Quad を上面に寝かせる: X -90度で法線が +Y、文字の上が先端(-z)向きになる
            // 駒の上面 (y=0.20) より少し浮かせてあるので、五角形に隠れることはない
            kanjiQuad.transform.localRotation = Quaternion.Euler(-90f, 0, 0);
            var col = kanjiQuad.GetComponent<Collider>();
            if (col != null) Destroy(col);
            kanjiRend = kanjiQuad.GetComponent<MeshRenderer>();
        }
        bool wide = tex.width > tex.height; // 2文字 (成香など) は横長テクスチャ
        kanjiQuad.transform.localScale = wide ? new Vector3(0.85f, 0.45f, 1f) : new Vector3(0.62f, 0.62f, 1f);
        kanjiRend.sharedMaterial = KanjiMaterial(texName, tex, ShogiLogic.IsPromoted(kind));
        kanjiQuad.SetActive(true);
    }

    // 持ち駒表示用: 盤外の駒 (クリック対象)
    public void SetupHand(PieceKind k, int own, Material mat, Mesh sharedMesh, int count)
    {
        isHandPiece = true; handKind = k;
        Setup(k, own, mat, sharedMesh);
        // 枚数は画面右の持ち駒ボタンに表示されるので、3D駒には漢字だけを出す
    }
}
