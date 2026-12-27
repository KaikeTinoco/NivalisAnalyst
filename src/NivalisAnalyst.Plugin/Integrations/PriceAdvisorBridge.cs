using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Nivalis.CraftingSystem;
using Nivalis.GhostSystem.Ai;
using Nivalis.GhostSystem.CustomerLoop;
using Nivalis.Locale;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Plugin.Integrations;

/// <summary>
/// Read-only soft-dependency bridge to NivalisPriceAdvisor (GUID: nivalis.priceadvisor).
/// Uses reflection with defensive caching and falls back to native game formulas when absent or changed.
/// </summary>
public sealed class PriceAdvisorBridge
{
    public const string PriceAdvisorGuid = "nivalis.priceadvisor";

    private readonly ManualLogSource _log;
    private bool _initialized;
    private bool _available;
    private bool _failureLogged;

    private FieldInfo? _targetSatField;
    private MethodInfo? _forgetMethod;
    private MethodInfo? _planMethod;
    private FieldInfo? _planPricesField;
    private MethodInfo? _computeMethod;
    private MethodInfo? _computeNewMethod;
    private FieldInfo? _sugPriceField;
    private FieldInfo? _sugEarnField;
    private FieldInfo? _sugGroupsField;
    private FieldInfo? _gsNameField;
    private FieldInfo? _gsShareField;
    private FieldInfo? _gsNowField;
    private FieldInfo? _gsAtSugField;
    private FieldInfo? _gsOrdersNowField;
    private FieldInfo? _gsOrdersAtSugField;

    public bool IsInstalled { get; private set; }
    public bool IsActive => _available;

    public PriceAdvisorBridge(ManualLogSource log)
    {
        _log = log;
    }

    public void Initialize(bool enableIntegration)
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            IsInstalled = IL2CPPChainloader.Instance.Plugins.ContainsKey(PriceAdvisorGuid);
            if (!IsInstalled || !enableIntegration)
            {
                _available = false;
                return;
            }

            var paAsm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "NivalisPriceAdvisor", StringComparison.OrdinalIgnoreCase));

            if (paAsm == null)
            {
                _log.LogWarning("NivalisPriceAdvisor plugin registered but assembly not found; using native fallback.");
                return;
            }

            var pluginType = paAsm.GetType("NivalisPriceAdvisor.Plugin");
            var advisorType = paAsm.GetType("NivalisPriceAdvisor.Advisor");
            var suggestionType = paAsm.GetType("NivalisPriceAdvisor.Suggestion");
            var groupScoreType = paAsm.GetType("NivalisPriceAdvisor.GroupScore");

            if (pluginType == null || advisorType == null || suggestionType == null || groupScoreType == null)
            {
                _log.LogWarning("NivalisPriceAdvisor types changed; using native fallback.");
                return;
            }

            _targetSatField = pluginType.GetField("TargetSatisfaction", BindingFlags.Public | BindingFlags.Static);
            _forgetMethod = advisorType.GetMethod("Forget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            _planMethod = advisorType.GetMethod(
                "Plan",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[]
                {
                    typeof(Venue),
                    typeof(IList<MealMenuItem>),
                    typeof(IDictionary<IntPtr, (int, int)>),
                    typeof(float)
                },
                null);

            var planType = paAsm.GetType("NivalisPriceAdvisor.MenuPlan") ?? paAsm.GetType("MenuPlan");
            _planPricesField = planType?.GetField("Prices", BindingFlags.Public | BindingFlags.Instance);

            _computeMethod = advisorType.GetMethod(
                "Compute",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[]
                {
                    typeof(Venue),
                    typeof(MealMenuItem),
                    typeof(int),
                    typeof(int),
                    typeof(IList<MealMenuItem>),
                    typeof(IDictionary<IntPtr, int>),
                    typeof(int)
                },
                null);

            _computeNewMethod = advisorType.GetMethod(
                "ComputeNew",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[]
                {
                    typeof(Venue),
                    typeof(IRecipe),
                    typeof(string),
                    typeof(int),
                    typeof(int),
                    typeof(IList<MealMenuItem>)
                },
                null);

            _sugPriceField = suggestionType.GetField("Price", BindingFlags.Public | BindingFlags.Instance);
            _sugEarnField = suggestionType.GetField("Earn", BindingFlags.Public | BindingFlags.Instance);
            _sugGroupsField = suggestionType.GetField("Groups", BindingFlags.Public | BindingFlags.Instance);

            _gsNameField = groupScoreType.GetField("Name", BindingFlags.Public | BindingFlags.Instance);
            _gsShareField = groupScoreType.GetField("Share", BindingFlags.Public | BindingFlags.Instance);
            _gsNowField = groupScoreType.GetField("Now", BindingFlags.Public | BindingFlags.Instance);
            _gsAtSugField = groupScoreType.GetField("AtSuggested", BindingFlags.Public | BindingFlags.Instance);
            _gsOrdersNowField = groupScoreType.GetField("OrdersNow", BindingFlags.Public | BindingFlags.Instance);
            _gsOrdersAtSugField = groupScoreType.GetField("OrdersAtSuggested", BindingFlags.Public | BindingFlags.Instance);

            _available = _computeMethod != null && _sugPriceField != null;
            if (_available)
            {
                _log.LogInfo($"Integrated with NivalisPriceAdvisor (read-only, TargetSatisfaction={ReadTargetSatisfaction(80):0}%).");
            }
            else
            {
                _log.LogWarning("NivalisPriceAdvisor.Advisor.Compute signature did not match; using native fallback.");
            }
        }
        catch (Exception ex)
        {
            _available = false;
            _log.LogWarning($"Failed to bind NivalisPriceAdvisor bridge (using native fallback): {ex.Message}");
        }
    }

    public float ReadTargetSatisfaction(int fallback)
    {
        if (!_available || _targetSatField == null)
            return fallback;

        try
        {
            if (_targetSatField.GetValue(null) is ConfigEntry<int> entry)
                return Math.Clamp(entry.Value, 0, 100);
        }
        catch
        {
            // Fall through to fallback value.
        }

        return fallback;
    }

    public void InvalidateCache()
    {
        if (!_available || _forgetMethod == null) return;
        try
        {
            _forgetMethod.Invoke(null, null);
        }
        catch (Exception ex)
        {
            LogOnce($"PriceAdvisor Forget failed: {ex.Message}");
        }
    }

    public Dictionary<IntPtr, int>? TryComputeMenuPlan(
        Venue venue,
        IList<MealMenuItem> menu,
        IDictionary<IntPtr, (int MinCents, int MaxCents)> ranges,
        float targetSatisfaction)
    {
        if (!_available || _planMethod == null || _planPricesField == null || menu.Count == 0)
            return null;

        try
        {
            object? plan = _planMethod.Invoke(null, new object[] { venue, menu, ranges, targetSatisfaction });
            if (plan == null) return null;

            return _planPricesField.GetValue(plan) as Dictionary<IntPtr, int>;
        }
        catch (Exception ex)
        {
            LogOnce($"PriceAdvisor Plan failed: {ex.Message}");
            return null;
        }
    }

    public MenuItemSnapshot? TryEvaluateMenuItem(
        Venue venue,
        MealMenuItem item,
        IList<MealMenuItem> menu,
        int minPrice,
        int maxPrice,
        int currentPriceCents,
        string name,
        bool isDrink,
        int ordersCount,
        string supplyState,
        int forcedSuggestedCents = -1)
    {
        if (!_available || _computeMethod == null)
            return null;

        try
        {
            var prices = new Dictionary<IntPtr, int>();
            for (int i = 0; i < menu.Count; i++)
            {
                var mi = menu[i];
                if (mi != null)
                    prices[mi.Pointer] = mi.Price;
            }

            object? suggestion = _computeMethod.Invoke(null, new object[] { venue, item, minPrice, maxPrice, menu, prices, forcedSuggestedCents });
            if (suggestion == null) return null;

            return MapSuggestionToMenuItem(suggestion, name, isDrink, currentPriceCents, ordersCount, supplyState);
        }
        catch (Exception ex)
        {
            LogOnce($"PriceAdvisor Compute failed: {ex.Message}");
            return null;
        }
    }

    public RecommendedRecipeSnapshot? TryEvaluateCandidateRecipe(
        Venue venue,
        IRecipe recipe,
        string name,
        bool isDrink,
        int minPrice,
        int maxPrice,
        IList<MealMenuItem> menu,
        int sharedIngredients)
    {
        if (!_available || _computeNewMethod == null)
            return null;

        try
        {
            object? suggestion = _computeNewMethod.Invoke(null, new object[] { venue, recipe, name, minPrice, maxPrice, menu });
            if (suggestion == null) return null;

            int sugPrice = ToCoins(ReadInt(_sugPriceField, suggestion, 0));
            double earn = ToCoinsDouble(ReadDouble(_sugEarnField, suggestion, 0));
            var groups = ReadGroups(suggestion);

            float weightedSat = ComputeWeightedSat(groups, useSuggested: true);

            return new RecommendedRecipeSnapshot
            {
                Name = name,
                IsDrink = isDrink,
                SuggestedPrice = sugPrice,
                EstimatedProfit = earn,
                Satisfaction = weightedSat,
                SharedIngredientsCount = sharedIngredients,
                Source = "PriceAdvisor"
            };
        }
        catch (Exception ex)
        {
            LogOnce($"PriceAdvisor ComputeNew failed: {ex.Message}");
            return null;
        }
    }

    public static float EvaluateNativeRecipeScore(
        List<(DemographicGroup Group, float Share)> groups,
        Il2CppSystem.Collections.Generic.HashSet<int>? locationPrefs,
        IRecipe recipe,
        int price)
    {
        if (groups.Count == 0 || locationPrefs == null)
            return 0f;

        float totalShare = 0f;
        float weighted = 0f;
        foreach (var (group, share) in groups)
        {
            if (group == null || share <= 0f) continue;
            try
            {
                var breakdown = group.CalculateRecipeJudgementBreakdown(recipe, price, locationPrefs);
                float score = Math.Clamp(breakdown.FinalScore * 100f, 0f, 100f);
                weighted += score * share;
                totalShare += share;
            }
            catch
            {
                // Ignore single recipe evaluation failure.
            }
        }

        return totalShare > 0f ? weighted / totalShare : 0f;
    }

    private MenuItemSnapshot MapSuggestionToMenuItem(
        object suggestion,
        string name,
        bool isDrink,
        int currentPrice,
        int ordersCount,
        string supplyState)
    {
        int suggestedPrice = ToCoins(ReadInt(_sugPriceField, suggestion, currentPrice));
        double earn = ToCoinsDouble(ReadDouble(_sugEarnField, suggestion, 0));
        var groups = ReadGroups(suggestion);

        float satNow = ComputeWeightedSat(groups, useSuggested: false);
        float satSug = ComputeWeightedSat(groups, useSuggested: true);

        return new MenuItemSnapshot
        {
            Name = name,
            IsDrink = isDrink,
            CurrentPrice = ToCoins(currentPrice),
            SuggestedPrice = suggestedPrice,
            PriceSource = "PriceAdvisor",
            CurrentSatisfaction = satNow,
            SuggestedSatisfaction = satSug,
            EstimatedProfit = earn,
            OrdersCount = ordersCount,
            SupplyState = supplyState,
            GroupScores = groups
        };
    }

    public static int ToCoins(int rawCentsOrCoins)
        => rawCentsOrCoins >= 100 ? (int)Math.Round(rawCentsOrCoins / 100.0) : rawCentsOrCoins;

    public static double ToCoinsDouble(double rawCentsOrCoins)
        => Math.Abs(rawCentsOrCoins) >= 100.0 ? rawCentsOrCoins / 100.0 : rawCentsOrCoins;

    private List<MenuGroupScoreSnapshot> ReadGroups(object suggestion)
    {
        var result = new List<MenuGroupScoreSnapshot>();
        if (_sugGroupsField?.GetValue(suggestion) is not System.Collections.IEnumerable enumerable)
            return result;

        foreach (var g in enumerable)
        {
            if (g == null) continue;
            result.Add(new MenuGroupScoreSnapshot
            {
                GroupName = _gsNameField?.GetValue(g) as string ?? "Group",
                Share = ReadFloat(_gsShareField, g, 0f),
                ScoreNow = NormalizeScorePct(ReadFloat(_gsNowField, g, 0f)),
                ScoreAtSuggested = NormalizeScorePct(ReadFloat(_gsAtSugField, g, 0f)),
                OrdersNow = ReadBool(_gsOrdersNowField, g, true),
                OrdersAtSuggested = ReadBool(_gsOrdersAtSugField, g, true)
            });
        }

        return result;
    }

    private static float ComputeWeightedSat(List<MenuGroupScoreSnapshot> groups, bool useSuggested)
    {
        if (groups.Count == 0) return 0f;
        float shareSum = 0f;
        float total = 0f;
        foreach (var g in groups)
        {
            if (g.Share <= 0f) continue;
            total += (useSuggested ? g.ScoreAtSuggested : g.ScoreNow) * g.Share;
            shareSum += g.Share;
        }
        return shareSum > 0f ? total / shareSum : 0f;
    }

    private static float NormalizeScorePct(float raw)
        => raw <= 1.5f ? Math.Clamp(raw * 100f, 0f, 100f) : Math.Clamp(raw, 0f, 100f);

    private static int ReadInt(FieldInfo? f, object obj, int fallback)
        => f?.GetValue(obj) is int v ? v : fallback;

    private static float ReadFloat(FieldInfo? f, object obj, float fallback)
        => f?.GetValue(obj) is float v ? v : fallback;

    private static double ReadDouble(FieldInfo? f, object obj, double fallback)
        => f?.GetValue(obj) is double v ? v : fallback;

    private static bool ReadBool(FieldInfo? f, object obj, bool fallback)
        => f?.GetValue(obj) is bool v ? v : fallback;

    private void LogOnce(string msg)
    {
        if (_failureLogged) return;
        _failureLogged = true;
        _log.LogWarning(msg);
    }
}
