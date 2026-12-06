using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

// Universalus progreso sekimas bet kuriam Objective (rąstai, duobė, griovimas).
// Rodo tekstą ir juostą planšetėje; pasiekus tikslą užsidega popup tame pačiame Canvas.
public class ObjectiveTracker : MonoBehaviour
{
    [Header("Ką sekti")]
    public Objective objective;               // pvz. LogLoadingObjective
    public string title = "Logs loaded";
    public string unit = "";                  // pvz. " / 9" jei nori, paliekama tuščia
    [Tooltip("Jei objective yra LogLoadingObjective, rodyti 'x / y' vietoj procentų")]
    public bool showCount = true;

    [Header("Planšetės HUD")]
    public TextMeshProUGUI percentLabel;
    public Image fillBar;                     // Image Type = Filled, Horizontal, Left
    public RectTransform popupParent;         // planšetės Canvas

    [Header("Pabaiga")]
    [Range(0.05f, 1f)] public float completionFraction = 1f;
    public string popupTitle = "Level complete!";
    [TextArea] public string popupMessage = "";
    public string continueLabel = "Keep going";
    public string nextLabel = "Next Level";
    public string nextSceneName = "Level 3";

    GameObject popupRoot;
    bool goalReached;
    float clock;

    void Update()
    {
        clock -= Time.deltaTime;
        if (clock > 0) return;
        clock = 0.1f;
        Refresh();
    }

    void Refresh()
    {
        if (!objective) return;
        float p = Mathf.Clamp01(objective.Progress);
        if (fillBar) fillBar.fillAmount = p;

        if (percentLabel)
        {
            var logs = objective as LogLoadingObjective;
            if (showCount && logs && logs.requiredLogs > 0)
                percentLabel.text = $"{title}\n{Mathf.RoundToInt(p * logs.requiredLogs)} / {logs.requiredLogs}";
            else
                percentLabel.text = $"{title}\n{Mathf.RoundToInt(p * 100)}%";
        }

        if (!goalReached && p >= completionFraction) { goalReached = true; ShowPopup(); }
        else if (goalReached && p < completionFraction * 0.95f) { goalReached = false; if (popupRoot) popupRoot.SetActive(false); }
    }

    void ShowPopup()
    {
        if (!popupParent) { Debug.Log("[ObjectiveTracker] Goal reached (no popup parent)."); return; }
        if (!popupRoot) BuildPopup();
        popupRoot.transform.SetAsLastSibling();
        popupRoot.SetActive(true);
    }

    void BuildPopup()
    {
        popupRoot = new GameObject("CompletionPopup", typeof(RectTransform));
        var r = (RectTransform)popupRoot.transform;
        r.SetParent(popupParent, false);
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        r.localScale = Vector3.one; r.localRotation = Quaternion.identity;

        var bg = popupRoot.AddComponent<Image>();
        bg.color = new Color(0.055f, 0.085f, 0.11f, 1f);
        bg.raycastTarget = true;

        float W = popupParent.rect.width > 1 ? popupParent.rect.width : 640;
        float H = popupParent.rect.height > 1 ? popupParent.rect.height : 400;
        float m = Mathf.Min(W, H);

        Label("Title", popupTitle, new Vector2(.05f, .62f), new Vector2(.95f, .94f), Mathf.RoundToInt(m * .12f), true);
        Label("Message", popupMessage, new Vector2(.08f, .42f), new Vector2(.92f, .62f), Mathf.RoundToInt(m * .075f), false);

        if (H > W)
        {
            Button("Continue", continueLabel, new Vector2(.08f, .24f), new Vector2(.92f, .38f), Mathf.RoundToInt(m * .085f), HidePopup);
            Button("Next", nextLabel, new Vector2(.08f, .06f), new Vector2(.92f, .20f), Mathf.RoundToInt(m * .085f), Next);
        }
        else
        {
            Button("Continue", continueLabel, new Vector2(.06f, .10f), new Vector2(.47f, .32f), Mathf.RoundToInt(m * .085f), HidePopup);
            Button("Next", nextLabel, new Vector2(.53f, .10f), new Vector2(.94f, .32f), Mathf.RoundToInt(m * .085f), Next);
        }
        popupRoot.SetActive(false);
    }

    TextMeshProUGUI Label(string name, string text, Vector2 min, Vector2 max, int size, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(popupRoot.transform, false);
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.enableAutoSizing = true;
        t.fontSizeMin = 8; t.fontSizeMax = Mathf.Max(8, size);
        t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        t.alignment = TextAlignmentOptions.Center; t.color = Color.white; t.raycastTarget = false;
        return t;
    }

    void Button(string name, string label, Vector2 min, Vector2 max, int size, UnityEngine.Events.UnityAction click)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(popupRoot.transform, false);
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.color = new Color(0.16f, 0.38f, 0.72f, 0.96f);
        var b = go.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = img; b.onClick.AddListener(click);
        var c = b.colors;
        c.highlightedColor = new Color(0.25f, 0.52f, 0.90f, 1f);
        c.pressedColor = new Color(0.12f, 0.28f, 0.55f, 1f);
        b.colors = c;
        var txt = Label("Label", label, Vector2.zero, Vector2.one, size, true);
        txt.transform.SetParent(go.transform, false);
    }

    void HidePopup() { if (popupRoot) popupRoot.SetActive(false); }

    void Next()
    {
        HidePopup();
        if (Application.CanStreamedLevelBeLoaded(nextSceneName)) SceneManager.LoadScene(nextSceneName);
        else Debug.LogError($"[ObjectiveTracker] Scene '{nextSceneName}' is not in Build Profiles.");
    }
}