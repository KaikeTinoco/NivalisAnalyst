using BepInEx.Logging;
using HarmonyLib;
using Nivalis.GhostSystem.CustomerLoop;
using Nivalis.Locale.UI;
using NivalisAnalyst.Plugin.Config;
using NivalisAnalyst.Plugin.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.Patches;

[HarmonyPatch(typeof(VenueWindow))]
public static class VenueWindowPatch
{
    private const string ButtonObjectName = "NivalisAnalyst_OpenButton";

    private static ManualLogSource? _log;
    private static AnalystConfig? _config;
    private static Venue? _lastVenue;

    public static Venue? LastSelectedVenue => _lastVenue;

    public static void Initialize(ManualLogSource log, AnalystConfig config)
    {
        _log = log;
        _config = config;
    }

    [HarmonyPatch(nameof(VenueWindow.Refresh))]
    [HarmonyPostfix]
    public static void RefreshPostfix(VenueWindow __instance)
    {
        TryInjectButton(__instance);
    }

    [HarmonyPatch(nameof(VenueWindow.Open), new[] { typeof(Venue), typeof(bool), typeof(Nivalis.GhostSystem.Ai.Person), typeof(bool) })]
    [HarmonyPostfix]
    public static void OpenPostfix(VenueWindow __instance, Venue venue)
    {
        _lastVenue = venue;
        TryInjectButton(__instance);
    }

    [HarmonyPatch(nameof(VenueWindow.OnSelectedVenueChanged))]
    [HarmonyPostfix]
    public static void SelectedVenueChangedPostfix(Venue newVenue)
    {
        if (newVenue != null)
            _lastVenue = newVenue;
    }

    private static void TryInjectButton(VenueWindow? window)
    {
        if (window == null || _config == null || !_config.InjectVenueButton.Value)
            return;

        try
        {
            _lastVenue = window._selectedVenue ?? _lastVenue;

            var labelTransform = window.venueNameLabel != null ? window.venueNameLabel.transform : window.transform;
            var headerParent = labelTransform.parent != null ? labelTransform.parent : window.transform;

            if (headerParent.Find(ButtonObjectName) != null)
                return;

            var go = new GameObject(ButtonObjectName);
            go.transform.SetParent(headerParent, false);

            var img = go.AddComponent<Image>();
            img.color = new Color(0.06f, 0.45f, 0.58f, 0.95f);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-18f, 0f);
            rt.sizeDelta = new Vector2(118f, 34f);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((UnityAction)(() =>
            {
                AnalystPanelController.Instance?.OpenForVenue(_lastVenue);
            }));

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            var font = AnalystPanelBuilder.FindFont();
            if (font != null) tmp.font = font;
            tmp.text = "AI Analyst";
            tmp.fontSize = 15f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            AnalystPanelBuilder.Stretch(tmp.rectTransform, 4f, 4f, 2f, 2f);

            _log?.LogInfo("Injected 'AI Analyst' button into VenueWindow.");
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"Could not inject 'AI Analyst' button into VenueWindow: {ex.Message}");
        }
    }
}
