using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.UI;
using TMPro;

/// <summary>
/// Level 1 "load &amp; haul" objective.
///
/// The player must excavate soil from the dig area and deliver it into the
/// marked spoil zone until a target volume has been dumped there. Soil is only
/// counted when it is actually deposited inside the spoil zone, so digging
/// inside the zone or dropping soil back onto the same spot does not progress
/// the goal.
///
/// Setup:
///  1. This component is already attached to the Level 1 "MenuController" object.
///  2. Tune the target volume and the spoil-zone centre/size in the Inspector.
///  3. A marker is drawn around the zone at runtime so the player can see it.
///  4. Reaching the target shows a popup offering "Keep Hauling" or "Finish".
/// </summary>
public class DigTracker : MonoBehaviour
{
    public static DigTracker I;

    [Header("Goal")]
    [Tooltip("How much soil (m³) must be dumped inside the spoil zone to finish the level.")]
    public float targetVolume = 0.5f;

    [Header("Spoil zone")]
    [Tooltip("World-space centre of the square drop zone on the ground.")]
    public Vector3 zoneCenter = new Vector3(0f, 0f, 4f);

    [Tooltip("Size of the square drop zone along X and Z (metres).")]
    public Vector2 zoneSize = new Vector2(3f, 3f);

    [Tooltip("Draw a bright outline + corner posts so the player can find the zone.")]
    public bool showZoneMarker = true;

    [Tooltip("Colour of the zone marker.")]
    public Color zoneColor = new Color(0.2f, 1f, 0.35f, 0.9f);

    [Header("HUD")]
    [Tooltip("Optional existing world-space canvas for the progress HUD. Generated if empty.")]
    public Canvas hudCanvas;

    [Tooltip("Optional label showing progress. Generated if empty.")]
    public TextMeshProUGUI percentLabel;

    [Tooltip("Optional fill-bar foreground. Generated if empty.")]
    public RectTransform fillBar;

    [Tooltip("Where to place the auto-generated HUD in world space.")]
    public Vector3 hudWorldPosition = new Vector3(0f, 1.6f, 8.8f);

    [Tooltip("Planšetės Canvas (RectTransform), ant kurio rodyti popup. Jei tuščia, naudojamas Hud Canvas.")]
    public RectTransform popupParent;

    [Tooltip("How often (seconds) to refresh the HUD and check the goal.")]
    [Min(0.05f)]
    public float tickInterval = 0.1f;

    [Header("Completion Popup")]
    [Tooltip("Show a popup when the target volume is reached.")]
    public bool useCompletionPopup = true;

    [Tooltip("Popup heading text.")]
    public string popupTitle = "Pit Excavated!";

    [Tooltip("Popup body text. Leave empty to auto-fill with the delivered amount.")]
    [TextArea]
    public string popupMessage = "";

    [Tooltip("Label on the button that dismisses the popup and keeps playing.")]
    public string continueButtonLabel = "Keep Hauling";

    [Tooltip("Label on the button that loads the next level.")]
    public string nextButtonLabel = "Finish Level";

    [Tooltip("Scene loaded when the player chooses 'Finish Level'.")]
    public string popupNextSceneName = "Level 2";

    DigPitObjective pitObjective;

    void FindPitObjective()
    {
        if (!pitObjective)
            pitObjective = FindAnyObjectByType<DigPitObjective>();
        if (!pitObjective) return;

        if (pitObjective.zone)
        {
            zoneCenter = pitObjective.zone.position;
            zoneSize = pitObjective.size;
        }
        targetVolume = Mathf.Max(0.01f, pitObjective.targetVolume);
    }

    void SyncPitProgress()
    {
        FindPitObjective();
        if (!pitObjective) return;
        float ratio = pitObjective.Progress;
        filled = Mathf.Clamp01(ratio) * targetVolume;

        if (filled < targetVolume)
        {
            goalReached = false;
            if (popupRoot) popupRoot.SetActive(false);
        }
    }

    float filled;
    bool goalReached;
    float tickClock;
    float fillBarMaxWidth = 400f;

    LineRenderer zoneLine;
    readonly Vector3[] perimPts = new Vector3[4 * 8];

    GameObject popupRoot;
    TextMeshProUGUI popupTitleText;
    TextMeshProUGUI popupMessageText;

    void Awake()
    {
        I = this;
        filled = 0f;
        goalReached = false;
        FindPitObjective();
    }

    void OnDestroy() { if (I == this) I = null; }

    void Start()
    {
        FindPitObjective();
        if (showZoneMarker) BuildZoneMarker();
        BuildHUDIfNeeded();
        SyncPitProgress();
        RefreshHUD();
    }

    void Update()
    {
        tickClock += Time.deltaTime;
        if (tickClock < tickInterval) return;
        tickClock = 0f;

        SyncPitProgress();
        if (filled > targetVolume) filled = targetVolume;

        if (showZoneMarker) UpdateZoneMarker();
        RefreshHUD();

        if (!goalReached && targetVolume > 0f && filled >= targetVolume)
            ReachGoal();
    }

    // ── goal logic ────────────────────────────────────────────────────────
    void ReachGoal()
    {
        goalReached = true;
        Debug.Log($"[DigTracker] Goal reached: {filled:0.00}/{targetVolume:0.00} m³ excavated from the pit.");
        if (useCompletionPopup) ShowCompletionPopup();
        else SceneManager.LoadScene(popupNextSceneName);
    }

    // ── HUD ───────────────────────────────────────────────────────────────
    void RefreshHUD()
    {
        float ratio = targetVolume > 0f ? Mathf.Clamp01(filled / targetVolume) : 0f;
        int pct = Mathf.RoundToInt(ratio * 100f);

        if (percentLabel)
            percentLabel.text = $"Excavated\n{filled:0.00} / {targetVolume:0.00} m³ ({pct}%)";

        if (fillBar)
        {
            var img = fillBar.GetComponent<Image>();
            if (img && img.type == Image.Type.Filled)
                img.fillAmount = ratio;
            else
            {
                var sz = fillBar.sizeDelta;
                sz.x = fillBarMaxWidth * ratio;
                fillBar.sizeDelta = sz;
            }
        }
    }

    void BuildHUDIfNeeded()
    {
        if (hudCanvas && percentLabel && fillBar) return;

        if (!hudCanvas)
        {
            var canvasGO = new GameObject("DigHUD");
            hudCanvas = canvasGO.AddComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.WorldSpace;
            canvasGO.AddComponent<UnityEngine.UI.CanvasScaler>();

            var rt = hudCanvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(500f, 150f);
            rt.position = hudWorldPosition;
            rt.rotation = Quaternion.identity;
            rt.localScale = Vector3.one * 0.01f;
        }

        var canvas = hudCanvas.GetComponent<RectTransform>();

        var bgGO = new GameObject("Background");
        bgGO.transform.SetParent(canvas, false);
        var bgImg = bgGO.AddComponent<UnityEngine.UI.Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.72f);
        var bgRt = bgGO.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

        var trackGO = new GameObject("BarTrack");
        trackGO.transform.SetParent(canvas, false);
        var trackImg = trackGO.AddComponent<UnityEngine.UI.Image>();
        trackImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);
        var trackRt = trackGO.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0.05f, 0.1f);
        trackRt.anchorMax = new Vector2(0.95f, 0.45f);
        trackRt.offsetMin = trackRt.offsetMax = Vector2.zero;
        fillBarMaxWidth = 400f;

        if (!fillBar)
        {
            var fillGO = new GameObject("BarFill");
            fillGO.transform.SetParent(trackGO.transform, false);
            var fillImg = fillGO.AddComponent<UnityEngine.UI.Image>();
            fillImg.color = new Color(0.95f, 0.55f, 0.1f, 1f);
            fillBar = fillGO.GetComponent<RectTransform>();
            fillBar.anchorMin = Vector2.zero;
            fillBar.anchorMax = new Vector2(0f, 1f);
            fillBar.pivot = new Vector2(0f, 0.5f);
            fillBar.offsetMin = fillBar.offsetMax = Vector2.zero;
            fillBar.sizeDelta = new Vector2(0f, 0f);
            fillBarMaxWidth = trackRt.rect.width > 0 ? trackRt.rect.width : 400f;
        }

        if (!percentLabel)
        {
            var textGO = new GameObject("PercentLabel");
            textGO.transform.SetParent(canvas, false);
            percentLabel = textGO.AddComponent<TextMeshProUGUI>();
            percentLabel.text = "Delivered\n0.00 / 0.00 m³ (0%)";
            percentLabel.fontSize = 34;
            percentLabel.alignment = TextAlignmentOptions.Center;
            percentLabel.color = Color.white;
            var textRt = textGO.GetComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0.05f, 0.45f);
            textRt.anchorMax = new Vector2(0.95f, 0.95f);
            textRt.offsetMin = textRt.offsetMax = Vector2.zero;
        }
    }

    // ── zone marker ───────────────────────────────────────────────────────
    void BuildZoneMarker()
    {
        var go = new GameObject("SpoilZoneMarker");
        zoneLine = go.AddComponent<LineRenderer>();
        zoneLine.useWorldSpace = true;
        zoneLine.loop = true;
        zoneLine.widthMultiplier = 0.05f;
        zoneLine.positionCount = perimPts.Length;
        zoneLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        zoneLine.receiveShadows = false;

        var shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Unlit/Color");
        zoneLine.material = new Material(shader);
        zoneLine.startColor = zoneColor;
        zoneLine.endColor = zoneColor;

        UpdateZoneMarker();
    }

    void UpdateZoneMarker()
    {
        if (!zoneLine) return;

        float y = zoneCenter.y;
        if (DigSystem.I) y = DigSystem.I.SurfaceY(zoneCenter);

        float hx = zoneSize.x * 0.5f;
        float hz = zoneSize.y * 0.5f;
        // Four corners + 8 samples per edge so the outline hugs the terrain.
        int n = perimPts.Length;
        int perEdge = n / 4;
        for (int i = 0; i < n; i++)
        {
            int edge = i / perEdge;
            float t = (i % perEdge) / (float)perEdge;
            Vector3 a, b;
            switch (edge)
            {
                case 0: a = new Vector3(-hx, 0, -hz); b = new Vector3(hx, 0, -hz); break;
                case 1: a = new Vector3(hx, 0, -hz); b = new Vector3(hx, 0, hz); break;
                case 2: a = new Vector3(hx, 0, hz); b = new Vector3(-hx, 0, hz); break;
                default: a = new Vector3(-hx, 0, hz); b = new Vector3(-hx, 0, -hz); break;
            }
            Vector3 local = Vector3.Lerp(a, b, t);
            Quaternion rotation = pitObjective && pitObjective.zone
                ? pitObjective.zone.rotation
                : Quaternion.identity;
            Vector3 p = zoneCenter + rotation * local;
            p.y = (DigSystem.I ? DigSystem.I.SurfaceY(p) : y) + 0.06f;
            perimPts[i] = p;
        }
        zoneLine.SetPositions(perimPts);
    }

    // ── completion popup (on the excavator tablet, matching Level 0 & Level 2) ─
    void ShowCompletionPopup()
    {
        if (!popupRoot) BuildPopup();

        string msg = string.IsNullOrWhiteSpace(popupMessage)
            ? $"You excavated {filled:0.00} m³ from the zone."
            : popupMessage;

        if (popupTitleText) popupTitleText.text = popupTitle;
        if (popupMessageText) popupMessageText.text = msg;
        if (popupRoot)
        {
            popupRoot.transform.SetAsLastSibling();
            popupRoot.SetActive(true);
        }
        Debug.Log("[DigTracker] Completion popup shown.");
    }

    void BuildPopup()
    {
        if (popupRoot) return;

        RectTransform parent = popupParent ? popupParent :
            (hudCanvas ? hudCanvas.GetComponent<RectTransform>() : null);

        float W, H;
        bool onTablet = parent != null;

        if (onTablet)
        {
            // Popup yra planšetės Canvas vaikas ir uždengia visą ekraną.
            popupRoot = new GameObject("CompletionPopup", typeof(RectTransform));
            var r = popupRoot.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            r.localScale = Vector3.one;
            r.localRotation = Quaternion.identity;
            r.SetAsLastSibling();
            W = parent.rect.width > 1f ? parent.rect.width : 640f;
            H = parent.rect.height > 1f ? parent.rect.height : 400f;
        }
        else
        {
            // Atsarginis variantas: pasaulio erdvės popup prieš žaidėją.
            var go = new GameObject("DigPopupCanvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            go.transform.localScale = Vector3.one * 0.001f;

            var cam = Camera.main;
            if (cam)
            {
                go.transform.position = cam.transform.position + cam.transform.forward * 2f;
                go.transform.rotation = Quaternion.LookRotation(go.transform.position - cam.transform.position);
            }
            else
            {
                go.transform.position = hudWorldPosition;
            }

            var canvasRect = go.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(640f, 400f);
            W = 640f; H = 400f;

            popupRoot = new GameObject("CompletionPopup", typeof(RectTransform));
            var root = popupRoot.GetComponent<RectTransform>();
            root.SetParent(go.transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
        }

        // Nepermatomas fonas: uždengia mygtukus po juo ir blokuoja spaudimus į juos.
        var dim = popupRoot.AddComponent<Image>();
        dim.color = new Color(0.055f, 0.085f, 0.11f, 1f);
        dim.raycastTarget = true;

        bool tall = H > W;
        int titleSize = Mathf.RoundToInt(Mathf.Min(W, H) * 0.12f);
        int bodySize = Mathf.RoundToInt(Mathf.Min(W, H) * 0.075f);
        int buttonSize = Mathf.RoundToInt(Mathf.Min(W, H) * 0.085f);

        popupTitleText = MakeLabel(popupRoot.transform, "Title", popupTitle,
            new Vector2(0.05f, 0.62f), new Vector2(0.95f, 0.94f), titleSize, TextAlignmentOptions.Center, true);

        popupMessageText = MakeLabel(popupRoot.transform, "Message", popupMessage,
            new Vector2(0.08f, 0.42f), new Vector2(0.92f, 0.62f), bodySize, TextAlignmentOptions.Center, false);

        if (tall)
        {
            MakeButton(popupRoot.transform, "Continue", continueButtonLabel,
                new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.38f), buttonSize, HidePopup);
            MakeButton(popupRoot.transform, "Next", nextButtonLabel,
                new Vector2(0.08f, 0.06f), new Vector2(0.92f, 0.20f), buttonSize, GoToNextLevel);
        }
        else
        {
            MakeButton(popupRoot.transform, "Continue", continueButtonLabel,
                new Vector2(0.06f, 0.10f), new Vector2(0.47f, 0.32f), buttonSize, HidePopup);
            MakeButton(popupRoot.transform, "Next", nextButtonLabel,
                new Vector2(0.53f, 0.10f), new Vector2(0.94f, 0.32f), buttonSize, GoToNextLevel);
        }

        popupRoot.SetActive(false);
    }

    TextMeshProUGUI MakeLabel(Transform parent, string name, string content,
        Vector2 aMin, Vector2 aMax, int size, TextAlignmentOptions align, bool bold)
    {
        var lgo = new GameObject(name, typeof(RectTransform));
        var rt = lgo.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = aMin; rt.anchorMax = aMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        var t = lgo.AddComponent<TextMeshProUGUI>();
        t.text = content;
        t.fontSize = Mathf.Max(6, size);
        // Shrink-to-fit so longer labels (e.g. "Finish Level") stay inside the button.
        t.enableAutoSizing = true;
        t.fontSizeMin = 8f;
        t.fontSizeMax = Mathf.Max(8, size);
        t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    void MakeButton(Transform parent, string name, string label,
        Vector2 aMin, Vector2 aMax, int size, UnityEngine.Events.UnityAction onClick)
    {
        var bgo = new GameObject(name, typeof(RectTransform));
        var rt = bgo.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = aMin; rt.anchorMax = aMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        var img = bgo.AddComponent<Image>();
        img.color = new Color(0.16f, 0.38f, 0.72f, 0.96f);

        var btn = bgo.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        var colors = btn.colors;
        colors.highlightedColor = new Color(0.25f, 0.52f, 0.90f, 1f);
        colors.pressedColor = new Color(0.12f, 0.28f, 0.55f, 1f);
        btn.colors = colors;

        var txt = MakeLabel(bgo.transform, "Label", label, Vector2.zero, Vector2.one, size, TextAlignmentOptions.Center, true);
        txt.raycastTarget = false;
    }

    void HidePopup()
    {
        if (popupRoot) popupRoot.SetActive(false);
        Debug.Log("[DigTracker] Keep hauling chosen.");
    }

    void GoToNextLevel()
    {
        if (popupRoot) popupRoot.SetActive(false);
        Debug.Log($"[DigTracker] Finish chosen - loading '{popupNextSceneName}'.");
        if (Application.CanStreamedLevelBeLoaded(popupNextSceneName))
        {
            goalReached = true;
            SceneManager.LoadScene(popupNextSceneName);
        }
        else
        {
            Debug.LogError($"[DigTracker] Scene '{popupNextSceneName}' is not in the build settings.");
        }
    }
}