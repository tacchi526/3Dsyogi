// GameManager.cs — 対局進行・入力・UI (Canvas/ボタン/成り選択/座標入力/高さセレクタ) を実行時に生成する (v3: 真の9x9x9)
// 座標: (x,y,z) = (筋,高さ,段)。x=筋1〜9、y=高さ1〜9、z=段1〜9。729マスすべて別マス。
// クリック移動: 盤面クリックで (x,z) を決め、y は画面の「高さセレクタ」(+/-ボタン、1〜9、
// 初期値は選択中の駒の今の y) で決める。座標入力では (x,y,z) を直接指定する。
// 持ち駒選択中の入力はその駒を打つ。ルール判定はすべて 3D (ShogiLogic.cs)。
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;

public class GameManager : MonoBehaviour
{
    ShogiLogic logic;
    BoardManager board;
    CameraOrbit orbit;

    int selX = -1, selY = -1, selZ = -1; // 内部座標 (0〜8)。y=高さ、z=段。
    PieceKind selHand = PieceKind.Empty;
    List<ShogiMove> currentMoves = new List<ShogiMove>();
    bool hasPending = false;
    ShogiMove pendingMove;
    bool gameOver = false;

    // クリック移動用の高さ (ユーザー座標 1〜9)。選択中の駒の今の y が初期値。持ち駒は 1。
    int clickHeight = 1;
    Text heightValueText;

    // 高さ表示フィルタ (-1 = 全層、0..8 = その高さだけ表示)
    int layerFilter = -1;
    List<Button> layerButtons = new List<Button>();

    Vector3 mouseDownPos;
    bool mouseDown = false;

    // UI
    Text turnText, statusText;
    Text selectionText, messageText;
    InputField coordInput;
    GameObject promotePanel;

    // Arduinoシリアル通信
    DoSomething serialInput;
    InputField portInput;
    Text serialStatusText, serialButtonText;
    Transform senteHandPanel, goteHandPanel;
    List<Button> handButtons = new List<Button>();

    void Awake()
    {
        EnsureEventSystem();
        logic = new ShogiLogic();
        board = gameObject.AddComponent<BoardManager>();
        board.logic = logic;
        serialInput = gameObject.AddComponent<DoSomething>();
        serialInput.board = board;
        serialInput.onStatus = s => { if (serialStatusText != null) serialStatusText.text = s; };
        SetupCameraAndLight();
        BuildUI();
    }

    void Start()
    {
        board.RefreshAll();
        UpdateUI();
    }

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
    }

    void SetupCameraAndLight()
    {
        // アンチエイリアス (縁のギザギザをなめらかにする) をオンにする
        QualitySettings.antiAliasing = 4;
        Camera cam = Camera.main;
        if (cam == null) cam = FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.18f, 0.23f);
            orbit = cam.gameObject.GetComponent<CameraOrbit>();
            if (orbit == null) orbit = cam.gameObject.AddComponent<CameraOrbit>();
            // 9層の立体盤が見えるよう、斜め上から少し引いて見る
            orbit.distance = 16.5f;
            orbit.pitch = 55f;
        }
        var light = FindAnyObjectByType<Light>();
        if (light != null)
        {
            light.type = LightType.Directional;
            light.intensity = 0.8f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.75f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
        // 補助光 (影の反対側から柔らかく照らすフィルライト)
        var fillGo = new GameObject("FillLight");
        fillGo.transform.SetParent(transform, false);
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.15f;
        fill.shadows = LightShadows.None;
        fill.color = new Color(0.85f, 0.9f, 1f);
        fill.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
        // 環境光を明るめに
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.65f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.28f, 0.22f);
        RenderSettings.ambientIntensity = 0.5f;
        // 地面 (影受け)
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = new Vector3(0, -0.34f, 0);
        ground.transform.localScale = new Vector3(4, 1, 4);
        var gm = ground.GetComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Standard"));
        mat.color = new Color(0.20f, 0.24f, 0.19f);
        mat.SetFloat("_Glossiness", 0.1f);
        gm.sharedMaterial = mat;
    }

    // ---------- UI 構築 ----------
    Font UiFont() { return PieceView.JapaneseFont(); }

    Text MakeText(Transform parent, string name, string text, int size, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = UiFont();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    Button MakeButton(Transform parent, string name, string label, int fontSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = new Color(0.92f, 0.88f, 0.76f);
        var btn = go.AddComponent<Button>();
        var colors = btn.colors;
        colors.highlightedColor = new Color(1f, 0.95f, 0.7f);
        colors.pressedColor = new Color(0.8f, 0.72f, 0.5f);
        btn.colors = colors;
        var txtGo = new GameObject("Label");
        txtGo.transform.SetParent(go.transform, false);
        var txt = txtGo.AddComponent<Text>();
        txt.font = UiFont();
        txt.text = label;
        txt.fontSize = fontSize;
        txt.color = Color.black;
        txt.alignment = TextAnchor.MiddleCenter;
        var rt = txtGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return btn;
    }

    void SetRect(RectTransform rt, float x, float y, float w, float h, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
    {
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    void BuildUI()
    {
        var canvasGo = new GameObject("Canvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        canvasGo.AddComponent<GraphicRaycaster>();

        // 上部バー
        var topBar = new GameObject("TopBar");
        topBar.transform.SetParent(canvasGo.transform, false);
        var topImg = topBar.AddComponent<Image>();
        topImg.color = new Color(0, 0, 0, 0.45f);
        SetRect(topBar.GetComponent<RectTransform>(), 0, 0, 0, 50, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1));
        turnText = MakeText(topBar.transform, "TurnText", "先手番", 26, Color.white, TextAnchor.MiddleLeft);
        var trt = turnText.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0, 0); trt.anchorMax = new Vector2(0, 1);
        trt.pivot = new Vector2(0, 0.5f);
        trt.anchoredPosition = new Vector2(20, 0); trt.sizeDelta = new Vector2(300, 50);
        statusText = MakeText(topBar.transform, "StatusText", "", 24, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleCenter);
        var srt = statusText.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0, 0); srt.anchorMax = new Vector2(1, 1);
        srt.anchoredPosition = Vector2.zero; srt.sizeDelta = Vector2.zero;

        // 選択中の駒の情報 (上部バーの下、左)
        selectionText = MakeText(canvasGo.transform, "SelectionText", "選択中の駒：なし", 20, new Color(1f, 0.95f, 0.6f), TextAnchor.MiddleLeft);
        var selt = selectionText.GetComponent<RectTransform>();
        selt.anchorMin = new Vector2(0, 1); selt.anchorMax = new Vector2(0, 1);
        selt.pivot = new Vector2(0, 1);
        selt.anchoredPosition = new Vector2(20, -68); selt.sizeDelta = new Vector2(700, 30);

        // 高さ表示フィルタ (左上): 1を選ぶと1段目だけ表示、「全」で全層表示
        BuildLayerFilter(canvasGo.transform);

        // Arduino接続パネル (高さ表示フィルタの下)
        BuildSerialPanel(canvasGo.transform);

        // 持ち駒パネル (左右)
        senteHandPanel = MakeHandPanel(canvasGo.transform, "SenteHand", new Vector2(1, 0), new Vector2(-10, 90), "先手の持ち駒");
        goteHandPanel = MakeHandPanel(canvasGo.transform, "GoteHand", new Vector2(1, 1), new Vector2(-10, -60), "後手の持ち駒");

        // 座標入力パネル (左下) と高さセレクタ (その右)
        BuildCoordPanel(canvasGo.transform);
        BuildHeightSelector(canvasGo.transform);

        // 下部ボタン
        var bottom = new GameObject("BottomBar");
        bottom.transform.SetParent(canvasGo.transform, false);
        var brt = bottom.GetComponent<RectTransform>();
        if (brt == null) brt = bottom.AddComponent<RectTransform>();
        SetRect(bottom.GetComponent<RectTransform>(), 0, 30, 700, 44, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f));
        var restartBtn = MakeButton(bottom.transform, "RestartButton", "最初から", 20);
        SetRect(restartBtn.GetComponent<RectTransform>(), -220, 0, 180, 44, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        restartBtn.onClick.AddListener(Restart);
        var resignBtn = MakeButton(bottom.transform, "ResignButton", "投了", 20);
        SetRect(resignBtn.GetComponent<RectTransform>(), 0, 0, 180, 44, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        resignBtn.onClick.AddListener(Resign);
        var viewBtn = MakeButton(bottom.transform, "ViewButton", "視点リセット", 20);
        SetRect(viewBtn.GetComponent<RectTransform>(), 220, 0, 180, 44, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        viewBtn.onClick.AddListener(() => { if (orbit != null) orbit.ResetView(); });

        // 成り選択パネル (初期は非表示)
        promotePanel = new GameObject("PromotePanel");
        promotePanel.transform.SetParent(canvasGo.transform, false);
        var pImg = promotePanel.AddComponent<Image>();
        pImg.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
        SetRect(promotePanel.GetComponent<RectTransform>(), 0, 0, 360, 150, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var pTitle = MakeText(promotePanel.transform, "Title", "成りますか?", 26, Color.white, TextAnchor.MiddleCenter);
        SetRect(pTitle.GetComponent<RectTransform>(), 0, 35, 360, 40, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var yesBtn = MakeButton(promotePanel.transform, "PromoteYes", "成る", 22);
        SetRect(yesBtn.GetComponent<RectTransform>(), -85, -30, 140, 50, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        yesBtn.onClick.AddListener(() => ResolvePromotion(true));
        var noBtn = MakeButton(promotePanel.transform, "PromoteNo", "不成", 22);
        SetRect(noBtn.GetComponent<RectTransform>(), 85, -30, 140, 50, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        noBtn.onClick.AddListener(() => ResolvePromotion(false));
        promotePanel.SetActive(false);
    }

    // 高さ表示フィルタ (左上): 「全」+ 1〜9 のボタン。数字を選ぶとその段だけ表示する。
    void BuildLayerFilter(Transform canvas)
    {
        var panel = new GameObject("LayerFilterPanel");
        panel.transform.SetParent(canvas, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0.5f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(20, -102);
        rt.sizeDelta = new Vector2(680, 44);

        var label = MakeText(panel.transform, "LayerFilterLabel", "高さ表示:", 18, Color.white, TextAnchor.MiddleLeft);
        var lrt = label.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0, 1); lrt.anchorMax = new Vector2(0, 1);
        lrt.pivot = new Vector2(0, 1);
        lrt.anchoredPosition = new Vector2(10, -6); lrt.sizeDelta = new Vector2(80, 32);

        string[] names = { "全", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var btn = MakeButton(panel.transform, "Layer_" + names[i], names[i], 18);
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 1); brt.anchorMax = new Vector2(0, 1);
            brt.pivot = new Vector2(0, 1);
            brt.anchoredPosition = new Vector2(92 + i * 58, -6); brt.sizeDelta = new Vector2(52, 32);
            btn.onClick.AddListener(() => SetLayerFilter(idx == 0 ? -1 : idx - 1));
            layerButtons.Add(btn);
        }
        UpdateLayerButtons();
    }

    void SetLayerFilter(int y) // y: 内部 0..8、-1 = 全層
    {
        layerFilter = y;
        if (board != null) board.SetVisibleHeight(y);
        Deselect();
        UpdateLayerButtons();
    }

    void UpdateLayerButtons()
    {
        for (int i = 0; i < layerButtons.Count; i++)
        {
            var img = layerButtons[i].GetComponent<Image>();
            if (img == null) continue;
            bool selected = (i == layerFilter + 1);
            img.color = selected ? new Color(1f, 0.85f, 0.4f) : new Color(0.92f, 0.88f, 0.76f);
        }
    }

    // Arduino接続パネル: ポート名入力 + 接続/切断ボタン + 状態表示 (9600bps固定)
    void BuildSerialPanel(Transform canvas)
    {
        var panel = new GameObject("SerialPanel");
        panel.transform.SetParent(canvas, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0.5f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(20, -154);
        rt.sizeDelta = new Vector2(680, 44);

        var label = MakeText(panel.transform, "SerialLabel", "Arduino:", 18, Color.white, TextAnchor.MiddleLeft);
        var lrt = label.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0, 1); lrt.anchorMax = new Vector2(0, 1);
        lrt.pivot = new Vector2(0, 1);
        lrt.anchoredPosition = new Vector2(10, -6); lrt.sizeDelta = new Vector2(80, 32);

        // ポート名入力欄 (例: COM3)
        var inputGo = new GameObject("PortInput");
        inputGo.transform.SetParent(panel.transform, false);
        var inputImg = inputGo.AddComponent<Image>();
        inputImg.color = Color.white;
        var irt = inputGo.GetComponent<RectTransform>();
        irt.anchorMin = new Vector2(0, 1); irt.anchorMax = new Vector2(0, 1);
        irt.pivot = new Vector2(0, 1);
        irt.anchoredPosition = new Vector2(92, -6); irt.sizeDelta = new Vector2(110, 32);
        portInput = inputGo.AddComponent<InputField>();
        portInput.characterLimit = 32;
        var textGo = new GameObject("Text");
        textGo.transform.SetParent(inputGo.transform, false);
        var inputText = textGo.AddComponent<Text>();
        inputText.font = UiFont();
        inputText.fontSize = 18;
        inputText.color = Color.black;
        inputText.alignment = TextAnchor.MiddleLeft;
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8, 0); trt.offsetMax = new Vector2(-8, 0);
        portInput.textComponent = inputText;
        portInput.text = "COM3";

        var baud = MakeText(panel.transform, "BaudLabel", "9600bps", 16,
            new Color(1, 1, 1, 0.8f), TextAnchor.MiddleLeft);
        var brt = baud.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0, 1); brt.anchorMax = new Vector2(0, 1);
        brt.pivot = new Vector2(0, 1);
        brt.anchoredPosition = new Vector2(210, -6); brt.sizeDelta = new Vector2(80, 32);

        var btn = MakeButton(panel.transform, "SerialButton", "接続", 18);
        var btnRt = btn.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0, 1); btnRt.anchorMax = new Vector2(0, 1);
        btnRt.pivot = new Vector2(0, 1);
        btnRt.anchoredPosition = new Vector2(296, -6); btnRt.sizeDelta = new Vector2(80, 32);
        serialButtonText = btn.GetComponentInChildren<Text>();
        btn.onClick.AddListener(ToggleSerial);

        serialStatusText = MakeText(panel.transform, "SerialStatus", "未接続", 16,
            new Color(0.7f, 0.95f, 1f), TextAnchor.MiddleLeft);
        var srt = serialStatusText.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0, 1); srt.anchorMax = new Vector2(0, 1);
        srt.pivot = new Vector2(0, 1);
        srt.anchoredPosition = new Vector2(388, -6); srt.sizeDelta = new Vector2(282, 32);
    }

    void ToggleSerial()
    {
        if (serialInput == null) return;
        if (serialInput.IsConnected)
        {
            serialInput.Disconnect();
            if (serialButtonText != null) serialButtonText.text = "接続";
        }
        else
        {
            string port = portInput != null ? portInput.text.Trim() : "COM3";
            if (port.Length == 0) port = "COM3";
            serialInput.Connect(port, 9600);
            if (serialButtonText != null)
                serialButtonText.text = serialInput.IsConnected ? "切断" : "接続";
        }
    }

    // 座標入力パネル: InputField (Unity標準UI) + 「移動」ボタン + 例と説明 + メッセージ
    void BuildCoordPanel(Transform canvas)
    {
        var panel = new GameObject("CoordPanel");
        panel.transform.SetParent(canvas, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0.5f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
        rt.pivot = new Vector2(0, 0);
        rt.anchoredPosition = new Vector2(10, 100);
        rt.sizeDelta = new Vector2(470, 160);

        var title = MakeText(panel.transform, "CoordTitle", "座標で移動  (x,y,z)", 20, Color.white, TextAnchor.MiddleLeft);
        var trt = title.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1);
        trt.pivot = new Vector2(0, 1);
        trt.anchoredPosition = new Vector2(12, -18); trt.sizeDelta = new Vector2(-24, 28);

        var hint = MakeText(panel.transform, "CoordHint", "x=筋 1〜9　y=高さ 1〜9　z=段 1〜9　　例：(5,2,7)", 16, new Color(1, 1, 1, 0.8f), TextAnchor.MiddleLeft);
        var hrt = hint.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1);
        hrt.pivot = new Vector2(0, 1);
        hrt.anchoredPosition = new Vector2(12, -44); hrt.sizeDelta = new Vector2(-24, 24);

        // 入力欄
        var inputGo = new GameObject("CoordInput");
        inputGo.transform.SetParent(panel.transform, false);
        var inputImg = inputGo.AddComponent<Image>();
        inputImg.color = Color.white;
        var irt = inputGo.GetComponent<RectTransform>();
        irt.anchorMin = new Vector2(0, 1); irt.anchorMax = new Vector2(0, 1);
        irt.pivot = new Vector2(0, 1);
        irt.anchoredPosition = new Vector2(12, -84); irt.sizeDelta = new Vector2(300, 36);
        coordInput = inputGo.AddComponent<InputField>();
        coordInput.characterLimit = 16;
        coordInput.contentType = InputField.ContentType.Standard;
        var textGo = new GameObject("Text");
        textGo.transform.SetParent(inputGo.transform, false);
        var inputText = textGo.AddComponent<Text>();
        inputText.font = UiFont();
        inputText.fontSize = 22;
        inputText.color = Color.black;
        inputText.alignment = TextAnchor.MiddleLeft;
        var trt2 = textGo.GetComponent<RectTransform>();
        trt2.anchorMin = Vector2.zero; trt2.anchorMax = Vector2.one;
        trt2.offsetMin = new Vector2(8, 0); trt2.offsetMax = new Vector2(-8, 0);
        coordInput.textComponent = inputText;
        var phGo = new GameObject("Placeholder");
        phGo.transform.SetParent(inputGo.transform, false);
        var phText = phGo.AddComponent<Text>();
        phText.font = UiFont();
        phText.text = "(5,2,7)";
        phText.fontSize = 22;
        phText.color = new Color(0, 0, 0, 0.4f);
        phText.alignment = TextAnchor.MiddleLeft;
        var prt = phGo.GetComponent<RectTransform>();
        prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
        prt.offsetMin = new Vector2(8, 0); prt.offsetMax = new Vector2(-8, 0);
        coordInput.placeholder = phText;

        var moveBtn = MakeButton(panel.transform, "CoordMoveButton", "移動", 22);
        var mrt = moveBtn.GetComponent<RectTransform>();
        mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(0, 1);
        mrt.pivot = new Vector2(0, 1);
        mrt.anchoredPosition = new Vector2(330, -84); mrt.sizeDelta = new Vector2(120, 36);
        moveBtn.onClick.AddListener(TryCoordinateMove);

        // エラー/成功メッセージ
        messageText = MakeText(panel.transform, "CoordMessage", "", 16, new Color(1f, 0.6f, 0.55f), TextAnchor.MiddleLeft);
        var mrt2 = messageText.GetComponent<RectTransform>();
        mrt2.anchorMin = new Vector2(0, 0); mrt2.anchorMax = new Vector2(1, 0);
        mrt2.pivot = new Vector2(0, 0);
        mrt2.anchoredPosition = new Vector2(12, 12); mrt2.sizeDelta = new Vector2(-24, 24);
    }

    // 高さセレクタ: クリック移動の y (高さ) を + / - ボタンで決める (1〜9)。
    // 初期値は選択中の駒の今の y。持ち駒選択中は 1。
    void BuildHeightSelector(Transform canvas)
    {
        var panel = new GameObject("HeightPanel");
        panel.transform.SetParent(canvas, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0.5f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
        rt.pivot = new Vector2(0, 0);
        rt.anchoredPosition = new Vector2(490, 100);
        rt.sizeDelta = new Vector2(210, 150);

        var title = MakeText(panel.transform, "HeightTitle", "高さ (クリック用)", 18, Color.white, TextAnchor.MiddleCenter);
        var trt = title.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1);
        trt.pivot = new Vector2(0, 1);
        trt.anchoredPosition = new Vector2(0, -18); trt.sizeDelta = new Vector2(0, 26);

        var minusBtn = MakeButton(panel.transform, "HeightMinus", "－", 24);
        var mrt = minusBtn.GetComponent<RectTransform>();
        mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(0, 1);
        mrt.pivot = new Vector2(0, 1);
        mrt.anchoredPosition = new Vector2(15, -64); mrt.sizeDelta = new Vector2(52, 40);
        minusBtn.onClick.AddListener(() => ChangeClickHeight(-1));

        heightValueText = MakeText(panel.transform, "HeightValue", "1", 30, Color.white, TextAnchor.MiddleCenter);
        var hvt = heightValueText.GetComponent<RectTransform>();
        hvt.anchorMin = new Vector2(0, 1); hvt.anchorMax = new Vector2(0, 1);
        hvt.pivot = new Vector2(0, 1);
        hvt.anchoredPosition = new Vector2(67, -64); hvt.sizeDelta = new Vector2(76, 40);

        var plusBtn = MakeButton(panel.transform, "HeightPlus", "＋", 24);
        var prt = plusBtn.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0, 1); prt.anchorMax = new Vector2(0, 1);
        prt.pivot = new Vector2(0, 1);
        prt.anchoredPosition = new Vector2(143, -64); prt.sizeDelta = new Vector2(52, 40);
        plusBtn.onClick.AddListener(() => ChangeClickHeight(1));

        var hint = MakeText(panel.transform, "HeightHint", "駒をクリックで盤面、\n高さはここで選ぶ", 14, new Color(1, 1, 1, 0.75f), TextAnchor.MiddleCenter);
        var hrt = hint.GetComponent<RectTransform>();
        hrt.anchorMin = new Vector2(0, 0); hrt.anchorMax = new Vector2(1, 0);
        hrt.pivot = new Vector2(0, 0);
        hrt.anchoredPosition = new Vector2(0, 8); hrt.sizeDelta = new Vector2(0, 36);
    }

    void ChangeClickHeight(int delta)
    {
        clickHeight = Mathf.Clamp(clickHeight + delta, 1, 9);
        UpdateHeightLabel();
    }

    void UpdateHeightLabel()
    {
        if (heightValueText != null) heightValueText.text = clickHeight.ToString();
    }

    void ShowMessage(string msg, bool isError)
    {
        if (messageText == null) return;
        messageText.text = msg;
        messageText.color = isError ? new Color(1f, 0.55f, 0.5f) : new Color(0.6f, 1f, 0.6f);
    }

    Transform MakeHandPanel(Transform canvas, string name, Vector2 anchor, Vector2 pos, string title)
    {
        var panel = new GameObject(name);
        panel.transform.SetParent(canvas, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0.4f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(200, 300);
        var titleText = MakeText(panel.transform, "Title", title, 18, Color.white, TextAnchor.MiddleCenter);
        var trt = titleText.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1);
        trt.pivot = new Vector2(0.5f, 1);
        trt.anchoredPosition = new Vector2(0, -16); trt.sizeDelta = new Vector2(0, 28);
        return panel.transform;
    }

    void RefreshHandPanels()
    {
        foreach (var b in handButtons) if (b != null) Destroy(b.gameObject);
        handButtons.Clear();
        foreach (var panel in new Transform[] { senteHandPanel, goteHandPanel })
        {
            if (panel == null) continue;
            var toDestroy = new List<GameObject>();
            foreach (Transform child in panel) if (child.name != "Title") toDestroy.Add(child.gameObject);
            foreach (var go in toDestroy) Destroy(go);
        }
        PieceKind[] kinds = { PieceKind.Fu, PieceKind.Kyo, PieceKind.Kei, PieceKind.Gin, PieceKind.Kin, PieceKind.Kaku, PieceKind.Hisha };
        BuildHandButtons(senteHandPanel, ShogiLogic.Sente, kinds);
        BuildHandButtons(goteHandPanel, ShogiLogic.Gote, kinds);
    }

    void BuildHandButtons(Transform panel, int owner, PieceKind[] kinds)
    {
        int idx = 0;
        for (int i = 0; i < kinds.Length; i++)
        {
            int count = logic.hands[owner, i];
            if (count <= 0) continue;
            string label = ShogiLogic.DisplayText(new Piece { kind = kinds[i], owner = owner }) + " ×" + count;
            var btn = MakeButton(panel, "Hand_" + kinds[i], label, 18);
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -52 - idx * 34);
            rt.sizeDelta = new Vector2(0, 30);
            btn.interactable = !gameOver && logic.turn == owner;
            PieceKind captured = kinds[i];
            btn.onClick.AddListener(() => SelectHand(captured));
            handButtons.Add(btn);
            idx++;
        }
        if (idx == 0)
        {
            var t = MakeText(panel.transform, "Empty", "(なし)", 16, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter);
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -52); rt.sizeDelta = new Vector2(0, 30);
        }
    }

    // ---------- 入力 ----------
    void Update()
    {
        // 座標入力欄で Enter を押したら移動 (ボタンと同じ動作)
        if (coordInput != null && coordInput.isFocused &&
            (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            TryCoordinateMove();
            return;
        }
        if (Input.GetMouseButtonDown(0))
        {
            mouseDownPos = Input.mousePosition;
            mouseDown = true;
        }
        if (Input.GetMouseButtonUp(0) && mouseDown)
        {
            mouseDown = false;
            if (Vector3.Distance(Input.mousePosition, mouseDownPos) < 6f)
                HandleClick();
        }
    }

    void HandleClick()
    {
        if (gameOver || hasPending) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 100f)) { Deselect(); return; }
        var pv = hit.collider != null ? hit.collider.GetComponent<PieceView>() : null;
        if (pv != null)
        {
            if (pv.isHandPiece) { SelectHand(pv.handKind); return; }
            OnBoardPieceClicked(pv);
            return;
        }
        // 盤面をクリックした場合: (x,z) を決め、y は高さセレクタの値を使う
        int bx, bz;
        if (BoardManager.WorldToBoard(hit.point, out bx, out bz))
        {
            if (selX >= 0 || selHand != PieceKind.Empty)
                TryMoveTo(bx, clickHeight - 1, bz);
            else
                Deselect();
            return;
        }
        Deselect();
    }

    void OnBoardPieceClicked(PieceView pv)
    {
        // 選択中の駒の移動先としてクリックされた場合 (敵駒 = 取る)
        if ((selX >= 0 || selHand != PieceKind.Empty) && pv.owner != logic.turn)
        {
            TryMoveTo(pv.boardX, pv.boardY, pv.boardZ);
            return;
        }
        if (pv.owner != logic.turn) { Deselect(); return; }
        SelectBoardPiece(pv.boardX, pv.boardY, pv.boardZ);
    }

    void SelectBoardPiece(int x, int y, int z)
    {
        selX = x; selY = y; selZ = z; selHand = PieceKind.Empty;
        currentMoves = logic.LegalMovesFrom(x, y, z);
        // 高さセレクタの初期値は選択中の駒の今の y
        clickHeight = y + 1;
        UpdateHeightLabel();
        board.ShowMarkers(currentMoves, x, y, z);
        board.HighlightPiece(x, y, z);
        UpdateSelectionInfo();
    }

    void SelectHand(PieceKind kind)
    {
        if (gameOver || hasPending) return;
        if (logic.hands[logic.turn, ShogiLogic.BaseIndex(kind)] <= 0) return;
        if (selHand == kind) { Deselect(); return; }
        selHand = kind; selX = -1; selY = -1; selZ = -1;
        currentMoves = logic.LegalDrops(kind);
        // 持ち駒のクリック打ちは高さ1から (セレクタで変えられる)
        clickHeight = 1;
        UpdateHeightLabel();
        board.ShowDropMarkers(currentMoves);
        UpdateSelectionInfo();
    }

    // クリック移動: 盤面クリックで (x,z)、高さセレクタで y を決める
    void TryMoveTo(int toX, int toY, int toZ)
    {
        var candidates = new List<ShogiMove>();
        foreach (var m in currentMoves)
            if (m.toX == toX && m.toY == toY && m.toZ == toZ) candidates.Add(m);
        if (candidates.Count == 0) { Deselect(); return; }
        if (candidates.Count == 1) { ApplyMove(candidates[0]); return; }
        // 成る/不成の2択
        pendingMove = candidates[0];
        hasPending = true;
        promotePanel.SetActive(true);
    }

    // ---------- 座標入力による移動 ----------
    // 流れ: 駒をクリックで選択 → 目的地 (x,y,z) を入力 → 移動ボタン (Enterでも可)
    // 持ち駒選択中はその駒を打つ。
    public void TryCoordinateMove()
    {
        if (gameOver || hasPending) return;
        if (selX < 0 && selHand == PieceKind.Empty)
        {
            ShowMessage("駒が選ばれていません", true);
            return;
        }
        string text = coordInput != null ? coordInput.text : "";
        UserCoord c;
        if (!CoordinateInput.TryParse(text, out c))
        {
            ShowMessage(CoordinateInput.ErrorMessage(text), true);
            return;
        }
        int toX = c.x - 1; // 筋 1〜9 → 内部 x 0〜8
        int toY = c.y - 1; // 高さ 1〜9 → 内部 y 0〜8
        int toZ = c.z - 1; // 段 1〜9 → 内部 z 0〜8
        var candidates = new List<ShogiMove>();
        foreach (var m in currentMoves)
            if (m.toX == toX && m.toY == toY && m.toZ == toZ) candidates.Add(m);
        if (candidates.Count == 0)
        {
            ShowMessage(selHand != PieceKind.Empty ? "その場所には打てません" : "その場所には動けません", true);
            return;
        }
        if (candidates.Count == 1) { ApplyMove(candidates[0]); return; }
        pendingMove = candidates[0];
        hasPending = true;
        promotePanel.SetActive(true);
    }

    void ResolvePromotion(bool promote)
    {
        if (!hasPending) return;
        promotePanel.SetActive(false);
        hasPending = false;
        var m = pendingMove;
        m.promote = promote;
        bool found = false;
        foreach (var legal in currentMoves)
            if (legal.toX == m.toX && legal.toY == m.toY && legal.toZ == m.toZ && legal.promote == promote) { found = true; break; }
        if (!found) m.promote = !promote;
        ApplyMove(m);
    }

    void ApplyMove(ShogiMove m)
    {
        if (!logic.ApplyMove(m)) { Deselect(); return; }
        Deselect();
        board.RefreshAll();
        UpdateUI();
        int enemy = logic.turn;
        if (logic.IsCheckmate(enemy))
        {
            gameOver = true;
            string winner = enemy == ShogiLogic.Sente ? "後手" : "先手";
            statusText.text = "詰み! " + winner + "の勝ちです";
        }
        else if (logic.IsInCheck(enemy))
        {
            statusText.text = "王手!";
        }
        else
        {
            statusText.text = "";
        }
        ShowMessage("移動しました", false);
        RefreshHandPanels();
        UpdateUI();
    }

    void Deselect()
    {
        selX = -1; selY = -1; selZ = -1; selHand = PieceKind.Empty;
        currentMoves.Clear();
        if (board != null) board.ClearMarkers();
        UpdateSelectionInfo();
    }

    void Restart()
    {
        logic = new ShogiLogic();
        board.logic = logic;
        gameOver = false;
        hasPending = false;
        clickHeight = 1;
        UpdateHeightLabel();
        if (promotePanel != null) promotePanel.SetActive(false);
        if (coordInput != null) coordInput.text = "";
        ShowMessage("", false);
        Deselect();
        board.RefreshAll();
        statusText.text = "";
        UpdateUI();
        RefreshHandPanels();
    }

    void Resign()
    {
        if (gameOver) return;
        gameOver = true;
        string winner = logic.turn == ShogiLogic.Sente ? "後手" : "先手";
        string loser = logic.turn == ShogiLogic.Sente ? "先手" : "後手";
        statusText.text = loser + "が投了しました。" + winner + "の勝ちです";
        Deselect();
        RefreshHandPanels();
        UpdateUI();
    }

    // 選択中の駒の名前と現在位置 (x,y,z)、手番を常に表示する
    void UpdateSelectionInfo()
    {
        if (selectionText == null) return;
        string turn = logic.turn == ShogiLogic.Sente ? "先手" : "後手";
        if (selHand != PieceKind.Empty)
        {
            string name = ShogiLogic.KindName(selHand);
            selectionText.text = "選択中：持ち駒 " + name + "（" + turn + "）　手番：" + turn;
        }
        else if (selX >= 0)
        {
            Piece p = logic.board[selX, selY, selZ];
            string name = p.IsEmpty ? "?" : ShogiLogic.KindName(ShogiLogic.BaseKind(p.kind));
            if (ShogiLogic.IsPromoted(p.kind)) name = "成" + name;
            string owner = p.owner == ShogiLogic.Sente ? "先手" : "後手";
            selectionText.text = "選択中：" + name + "（" + owner + "）　位置 (" + (selX + 1) + "," + (selY + 1) + "," + (selZ + 1) + ")　手番：" + turn;
        }
        else
        {
            selectionText.text = "選択中の駒：なし　手番：" + turn;
        }
    }

    void UpdateUI()
    {
        if (turnText != null)
            turnText.text = gameOver ? "対局終了" : (logic.turn == ShogiLogic.Sente ? "先手番" : "後手番");
        UpdateSelectionInfo();
        RefreshHandPanels();
    }
}
