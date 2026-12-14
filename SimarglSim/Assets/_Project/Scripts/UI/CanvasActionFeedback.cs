using UnityEngine;

namespace Simargl.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public sealed class CanvasActionFeedback : MonoBehaviour
    {
        private string message;
        private float hideAt;
        private bool failed;
        private TMPro.TextMeshProUGUI banner;

        private void OnEnable() => Application.logMessageReceived += OnMessage;

        private void OnDisable()
        {
            Application.logMessageReceived -= OnMessage;
            message = null;
            if (banner) banner.transform.parent.gameObject.SetActive(false);
        }

        private void OnMessage(string text, string stackTrace, LogType type)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith("[SIMARGL ML]", System.StringComparison.Ordinal))
                return;
            if (type != LogType.Error && type != LogType.Warning && type != LogType.Exception)
                return;

            failed = type != LogType.Warning;
            if (text.Contains("training folder"))
                message = "Дія недоступна. Папку не знайдено.";
            else if (text.Contains("запису Perception"))
                message = "Дія заблокована під час запису.";
            else
                message = failed ? "Виникла помилка." : "Є попередження.";
            hideAt = Time.unscaledTime + 7f;
        }

        private void Update()
        {
            if (message == null) return;
            if (Time.unscaledTime >= hideAt)
            {
                message = null;
                if (banner) banner.transform.parent.gameObject.SetActive(false);
                return;
            }
            if (!banner)
            {
                var box = (RectTransform)new GameObject("ActionFeedback", typeof(RectTransform)).transform;
                box.SetParent(transform, false);
                box.anchorMin = box.anchorMax = box.pivot = new Vector2(.5f, 1);
                box.anchoredPosition = new Vector2(0, -16);
                box.sizeDelta = new Vector2(Mathf.Min(590, ((RectTransform)transform).rect.width - 24), 64);
                box.gameObject.AddComponent<UnityEngine.UI.Image>().raycastTarget = false;
                var line = (RectTransform)new GameObject("Message", typeof(RectTransform)).transform;
                line.SetParent(box, false);
                line.anchorMin = Vector2.zero;
                line.anchorMax = Vector2.one;
                line.offsetMin = new Vector2(8, 2);
                line.offsetMax = new Vector2(-8, -2);
                banner = line.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
                var hud = GetComponentInParent<Simargl.World.LandscapeHud>();
                if (hud) banner.font = hud.MessageFont;
                banner.alignment = TMPro.TextAlignmentOptions.Center;
                banner.fontSize = 17;
                banner.raycastTarget = false;
            }
            banner.transform.parent.gameObject.SetActive(true);
            banner.transform.parent.GetComponent<UnityEngine.UI.Image>().color = failed ?
                new Color(.48f,.1f,.1f,.97f) : new Color(.36f,.24f,.04f,.97f);
            banner.text = message + " Деталі в Unity Console.";
        }
    }
}
