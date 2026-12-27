using BepInEx.Logging;
using Nivalis;
using Nivalis.CraftingSystem;
using Nivalis.GhostSystem.Ai;
using Nivalis.GhostSystem.CustomerLoop;
using Nivalis.InventorySystem;
using Nivalis.Locale;
using Nivalis.Locale.UI;
using NivalisAnalyst.Core.Models;
using NivalisAnalyst.Plugin.Config;
using NivalisAnalyst.Plugin.Integrations;

namespace NivalisAnalyst.Plugin.Collectors;

/// <summary>
/// Collects VenueSnapshot DTOs strictly on the Unity main thread.
/// </summary>
public sealed class GameDataCollector
{
    private readonly ManualLogSource _log;
    private readonly AnalystConfig _config;
    private readonly PriceAdvisorBridge _priceAdvisor;
    private readonly HashSet<string> _loggedSectionErrors = new(StringComparer.OrdinalIgnoreCase);

    public GameDataCollector(ManualLogSource log, AnalystConfig config, PriceAdvisorBridge priceAdvisor)
    {
        _log = log;
        _config = config;
        _priceAdvisor = priceAdvisor;
    }

    public List<Venue> GetPlayerVenues()
    {
        var result = new List<Venue>();
        try
        {
            // Preferred: official game helper used by VenueWindow itself.
            var il2cppList = new Il2CppSystem.Collections.Generic.List<Venue>();
            VenueWindow.GetNavigableVenues(il2cppList);
            for (int i = 0; i < il2cppList.Count; i++)
            {
                var v = il2cppList[i];
                if (v != null) result.Add(v);
            }

            if (result.Count > 0)
                return result;
        }
        catch (Exception ex)
        {
            LogSectionError("GetNavigableVenues", ex);
        }

        // Strict fallback: PlayerOwned only.
        try
        {
            var manager = VenueManager.Instance;
            if (manager == null)
                return result;

            var venues = manager._venues;
            if (venues == null)
                return result;

            for (int i = 0; i < venues.Length; i++)
            {
                var v = venues[i];
                if (v == null) continue;
                var rt = manager.GetRuntimeData(v);
                if (rt == null) continue;
                if (rt.PlayerOwned)
                {
                    result.Add(v);
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("GetPlayerVenuesFallback", ex);
        }

        return result;
    }

    public VenueSnapshot? Collect(Venue? venue, bool logSummary = false, bool invalidatePriceAdvisorCache = false)
    {
        if (venue == null) return null;

        try
        {
            var manager = VenueManager.Instance;
            if (manager == null) return null;

            var rt = manager.GetRuntimeData(venue);
            if (rt == null) return null;

            _priceAdvisor.Initialize(_config.UsePriceAdvisorIfPresent.Value);
            bool paActive = _config.UsePriceAdvisorIfPresent.Value && _priceAdvisor.IsActive;
            if (paActive && invalidatePriceAdvisorCache)
            {
                _priceAdvisor.InvalidateCache();
            }
            float targetSat = _priceAdvisor.ReadTargetSatisfaction(_config.FallbackTargetSatisfaction.Value);

            int currentDay = SafeGetCurrentDay();
            string venueName = SafeGetVenueName(venue);
            string districtName = SafeGetDistrictName(venue);
            int sceneIndex = venue.Location != null ? venue.Location.SceneIndex : -1;

            // Ratings & traffic
            float avgReview = NormalizeStarScore(Safe(() => rt.AvgReviewScore(), 0f));
            float dayScore = NormalizeStarScore(Safe(() => rt.DayScore(TimeOfDayManager.CurrentTime), 0f));
            int lifetimeReviews = rt.Reviews != null ? Safe(() => rt.Reviews.LifetimeCount, 0) : 0;
            if (avgReview <= 0f && rt.Reviews != null && lifetimeReviews > 0)
            {
                avgReview = NormalizeStarScore((float)rt.Reviews.LifetimeAverageScore);
            }

            // Reviews
            var reviews = CollectReviews(rt, currentDay);

            // Finances
            float dailyExpenses = rt.Finances != null ? Safe(() => (float)rt.Finances.CalculateStaffPayment(currentDay), 0f) : 0f;
            float avgDayIncome = Safe(() => rt.RecentAverageDayIncome(currentDay), 0f);
            int recentProfit = rt.Finances != null ? Safe(() => rt.Finances.GetProfitsForDay(Math.Max(0, currentDay - 1)), 0) : 0;

            // Seating, weather cover, comfort, decay, decorations, styles
            var layout = CollectLayoutAndFurniture(venue, rt);

            // Storage & stock
            var (normUsed, normCap, fridgeUsed, fridgeCap) = CollectStorage(rt);
            var lowStock = CollectLowStockRecipes(rt);
            var craftErrors = CollectCraftingErrors(rt);

            // Staff
            var staff = CollectStaff(rt);

            // Demographics
            var (demoGroupsRaw, locPrefs) = CollectRawDemographics(sceneIndex);

            // Menu items + PriceAdvisor integration
            var menuItemsManaged = CollectMenuItemObjects(rt);
            var (menuSnapshots, menuIngredients) = CollectMenuSnapshots(venue, rt, menuItemsManaged, demoGroupsRaw, locPrefs, paActive, targetSat);

            // Demographic snapshots with computed menu satisfaction
            var demoSnapshots = BuildDemographicSnapshots(rt, demoGroupsRaw, menuSnapshots);

            // Recommended new recipes (known recipes not currently on menu)
            var recommendedNew = CollectRecommendedNewRecipes(venue, rt, menuItemsManaged, menuIngredients, demoGroupsRaw, locPrefs, paActive);

            // Next level requirements
            var nextReq = CollectNextLevelRequirements(rt);

            int appliancesCount =
                (rt.FoodProcessors != null ? rt.FoodProcessors.Count : 0) +
                (rt.IngredientProcessors != null ? rt.IngredientProcessors.Count : 0);

            var snapshot = new VenueSnapshot
            {
                VenueId = venue.Pointer.ToString("X"),
                VenueName = venueName,
                DistrictName = districtName,
                Level = Math.Max(1, rt.CurrentLevel),
                Tier = Math.Max(1, venue.Tier),
                IsOpen = rt.IsOpen != null && Safe(() => rt.IsOpen.Value, false),
                CurrentDay = currentDay,
                AvgReviewScore = avgReview,
                DayScore = dayScore,
                LifetimeReviewCount = lifetimeReviews,
                TotalVisits = rt.TotalVisitsCount,
                MealsServed = rt.MealsServed,
                CurrentCustomers = Safe(() => rt.CountCurrentCustomers(), 0),
                DailyExpenses = dailyExpenses,
                RecentAverageDayIncome = avgDayIncome,
                RecentProfit = recentProfit,
                TablesCount = layout.TablesCount,
                SeatsCount = layout.SeatsCount,
                TotalChairSpots = layout.TotalChairSpots,
                TableSlotsCount = rt.TableSlots != null ? rt.TableSlots.Count : 0,
                UncoveredSeatsCount = venue.TablesAlwaysCovered ? 0 : layout.UncoveredSeatsCount,
                TablesAlwaysCovered = venue.TablesAlwaysCovered,
                HasUmbrella = layout.HasUmbrella,
                AppliancesCount = appliancesCount,
                MaxTables = rt.TableLimit,
                MaxStaff = rt.StaffLimit,
                MaxMenuItems = rt.MenuLimit,
                NextLevelRequirements = nextReq,
                CleanlinessScore = NormalizeCleanliness(Safe(() => rt.Cleanliness, 1f)),
                AverageFurnitureComfort = layout.AverageComfort,
                DecayedFurnitureCount = layout.DecayedCount,
                DecorationsCount = layout.DecorationsCount,
                AvailableDecorationSpots = layout.FreeDecorSpots,
                StolenFurnitureCount = rt.StolenFurniture != null ? rt.StolenFurniture.Count : 0,
                HasCrimeIncident = Safe(() => rt.IsCrime, false),
                FurnitureStyleCounts = layout.StyleCounts,
                StorageNormalUsed = normUsed,
                StorageNormalCapacity = normCap,
                StorageFridgeUsed = fridgeUsed,
                StorageFridgeCapacity = fridgeCap,
                LowStockRecipes = lowStock,
                CraftingErrors = craftErrors,
                Staff = staff,
                Demographics = demoSnapshots,
                MenuItems = menuSnapshots,
                RecommendedNewRecipes = recommendedNew,
                Reviews = reviews,
                PriceAdvisorActive = paActive,
                PriceAdvisorTargetSatisfaction = targetSat
            };

            if (logSummary)
            {
                _log.LogInfo($"Snapshot '{snapshot.VenueName}' ({snapshot.DistrictName}) Day {snapshot.CurrentDay}: " +
                             $"rating={snapshot.AvgReviewScore:0.00}, reviews={snapshot.Reviews.Count}, " +
                             $"tables={snapshot.TablesCount}, seats={snapshot.SeatsCount}, uncovered={snapshot.UncoveredSeatsCount}, " +
                             $"menu={snapshot.MenuItems.Count}, staff={snapshot.Staff.TotalStaff}, " +
                             $"clean={snapshot.CleanlinessScore * 100:0}%, PA={(snapshot.PriceAdvisorActive ? "active" : "fallback")}.");
            }

            return snapshot;
        }
        catch (Exception ex)
        {
            _log.LogError($"Failed to collect snapshot for venue: {ex}");
            return null;
        }
    }

    private static List<ReviewSnapshot> CollectReviews(VenueAreaGhost rt, int fallbackDay)
    {
        var list = new List<ReviewSnapshot>();
        var reviews = rt.Reviews;
        if (reviews == null) return list;

        int count = reviews.Count;
        // Take up to last 60 reviews to keep snapshot compact and responsive.
        int start = Math.Max(0, count - 60);
        for (int i = count - 1; i >= start; i--)
        {
            try
            {
                var r = reviews[i];
                string text = "";
                try { text = r.GenerateDescriptionString() ?? ""; } catch { }
                string item = "";
                try { item = r.MainItem != null ? r.MainItem.Name ?? "" : ""; } catch { }
                int day = fallbackDay;
                try { day = r.ReviewTime.GameplayGameDay; } catch { }

                list.Add(new ReviewSnapshot
                {
                    Score = NormalizeStarScore(r.Score),
                    Positive = r.Positive,
                    Day = day,
                    MainItem = item,
                    Text = text,
                    WasOrderTaken = r.WasOrderTaken,
                    RestaurantCleanliness = Math.Clamp(r.RestaurantCleanliness, 0f, 1f),
                    RainDiscomfort = Math.Clamp(r.RainDiscomfort, 0f, 1f),
                    SnowDiscomfort = Math.Clamp(r.SnowDiscomfort, 0f, 1f),
                    FurnitureComfort = Math.Clamp(r.FurnitureComfort, 0f, 1f),
                    ServiceQuality = Math.Clamp(r.ServiceQuality, 0f, 1f),
                    AllFoodDelivered = r.AllFoodDelivered,
                    DeliveredState = r.DeliveredState != null ? $"{r.DeliveredState.Count} item(s)" : ""
                });
            }
            catch
            {
                // Skip unreadable review entry.
            }
        }

        return list;
    }

    private sealed class LayoutStats
    {
        public int TablesCount;
        public int SeatsCount;
        public int TotalChairSpots;
        public int UncoveredSeatsCount;
        public bool HasUmbrella;
        public float AverageComfort = 1f;
        public int DecayedCount;
        public int DecorationsCount;
        public int FreeDecorSpots;
        public Dictionary<string, int> StyleCounts = new(StringComparer.OrdinalIgnoreCase);
    }

    private static LayoutStats CollectLayoutAndFurniture(Venue venue, VenueAreaGhost rt)
    {
        var stats = new LayoutStats();
        float comfortSum = 0f;
        int comfortCount = 0;

        var tables = rt.Tables;
        if (tables != null)
        {
            stats.TablesCount = tables.Count;
            for (int i = 0; i < tables.Count; i++)
            {
                try
                {
                    var table = tables[i].Value;
                    if (table == null) continue;

                    if (table.IsCover) stats.HasUmbrella = true;
                    if (table.CurrentDecay >= 0.45f) stats.DecayedCount++;

                    if (table.Item != null)
                    {
                        AddStyleCount(stats.StyleCounts, table.Item.FurnitureStyle);
                    }

                    comfortSum += Math.Clamp(table.Comfort, 0f, 1f);
                    comfortCount++;

                    if (table.ChairSpots != null) stats.TotalChairSpots += table.ChairSpots.Count;
                    if (table.SurfaceSpots != null)
                    {
                        int placed = table.Decorations != null ? table.Decorations.Count : 0;
                        stats.DecorationsCount += placed;
                        stats.FreeDecorSpots += Math.Max(0, table.SurfaceSpots.Count - placed);
                    }

                    if (table.Decorations != null)
                    {
                        for (int d = 0; d < table.Decorations.Count; d++)
                        {
                            try
                            {
                                var deco = table.Decorations[d].Value;
                                if (deco?.Item != null)
                                    AddStyleCount(stats.StyleCounts, deco.Item.FurnitureStyle);
                            }
                            catch { }
                        }
                    }

                    if (table.Chairs != null)
                    {
                        for (int c = 0; c < table.Chairs.Count; c++)
                        {
                            try
                            {
                                var chair = table.Chairs[c].Value;
                                if (chair == null) continue;
                                stats.SeatsCount++;
                                bool covered = venue.TablesAlwaysCovered || chair.Cover || table.IsCover || table.IsSlotCover;
                                if (!covered) stats.UncoveredSeatsCount++;
                                if (chair.CurrentDecay >= 0.45f) stats.DecayedCount++;
                                comfortSum += Math.Clamp(chair.Comfort, 0f, 1f);
                                comfortCount++;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        if (comfortCount > 0)
        {
            stats.AverageComfort = comfortSum / comfortCount;
        }
        else
        {
            stats.AverageComfort = Math.Clamp(Safe(() => rt.Comfort(), 1f), 0f, 1f);
        }

        return stats;
    }

    private static void AddStyleCount(Dictionary<string, int> dict, FurnitureStyle style)
    {
        if (style == FurnitureStyle.None) return;
        string key = style.ToString();
        dict.TryGetValue(key, out int count);
        dict[key] = count + 1;
    }

    private static (int NormUsed, int NormCap, int FridgeUsed, int FridgeCap) CollectStorage(VenueAreaGhost rt)
    {
        try
        {
            var inv = rt.JointInventory;
            if (inv != null)
            {
                return (inv.NormalCount, inv.NormalCapacity, inv.RefridgeratedCount, inv.RefridgeratedCapacity);
            }
        }
        catch { }
        return (0, 0, 0, 0);
    }

    private static List<string> CollectLowStockRecipes(VenueAreaGhost rt)
    {
        var list = new List<string>();
        try
        {
            var low = rt._lowStockRecipes;
            if (low == null) return list;
            for (int i = 0; i < low.Count; i++)
            {
                var r = low[i];
                string name = r?.Output.type != null ? r.Output.type.Name ?? "" : "";
                if (!string.IsNullOrWhiteSpace(name))
                    list.Add(name);
            }
        }
        catch { }
        return list;
    }

    private static List<string> CollectCraftingErrors(VenueAreaGhost rt)
    {
        var list = new List<string>();
        try
        {
            var errs = rt.craftingErrors;
            if (errs == null) return list;
            for (int i = 0; i < errs.Count; i++)
            {
                string? e = errs[i];
                if (!string.IsNullOrWhiteSpace(e))
                    list.Add(e);
            }
        }
        catch { }
        return list;
    }

    private StaffSnapshot CollectStaff(VenueAreaGhost rt)
    {
        int total = 0, cooks = 0, servers = 0, cleaners = 0, managers = 0, aboutToQuit = 0;
        float happinessSum = 0f;
        int happinessCount = 0;

        try
        {
            var staff = rt.staff;
            if (staff != null)
            {
                total = staff.Count;
                for (int i = 0; i < staff.Count; i++)
                {
                    try
                    {
                        var person = staff[i];
                        var data = person?.RuntimeData;
                        if (data == null) continue;

                        if (data.IsAboutToQuit) aboutToQuit++;
                        var tasks = data.Tasks;
                        if ((tasks & VenueTasks.Cooking) != 0) cooks++;
                        if ((tasks & VenueTasks.Serving) != 0) servers++;
                        if ((tasks & VenueTasks.Cleaning) != 0) cleaners++;
                        if ((tasks & VenueTasks.Managing) != 0) managers++;

                        float hap = data.WorkSatisfaction.Value;
                        float hapPct = hap <= 1.5f ? Math.Clamp(hap * 100f, 0f, 100f) : Math.Clamp(hap, 0f, 100f);
                        happinessSum += hapPct;
                        happinessCount++;
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectStaff", ex);
        }

        return new StaffSnapshot
        {
            TotalStaff = total,
            Cooks = cooks,
            Servers = servers,
            Cleaners = cleaners,
            Managers = managers,
            AverageHappiness = happinessCount > 0 ? happinessSum / happinessCount : 100f,
            AboutToQuitCount = aboutToQuit
        };
    }

    private (List<(DemographicGroup Group, float Share)> Groups, Il2CppSystem.Collections.Generic.HashSet<int>? Prefs) CollectRawDemographics(int sceneIndex)
    {
        var groups = new List<(DemographicGroup Group, float Share)>();
        if (sceneIndex < 0) return (groups, null);

        try
        {
            var dm = DemographicsManager.Instance;
            if (dm == null) return (groups, null);

            var loc = dm.GetGroupsForScene(sceneIndex);
            if (loc == null || loc.groups == null) return (groups, null);

            float rawSum = 0f;
            var rawList = new List<(DemographicGroup Group, float Raw)>();
            for (int i = 0; i < loc.groups.Count; i++)
            {
                var rep = loc.groups[i];
                if (rep.group == null || rep.representation <= 0f) continue;
                rawList.Add((rep.group, rep.representation));
                rawSum += rep.representation;
            }

            foreach (var (g, raw) in rawList)
            {
                groups.Add((g, rawSum > 0f ? raw / rawSum : 0f));
            }

            return (groups, loc.localPreferencesHashSet);
        }
        catch (Exception ex)
        {
            LogSectionError("CollectRawDemographics", ex);
            return (groups, null);
        }
    }

    private static List<MealMenuItem> CollectMenuItemObjects(VenueAreaGhost rt)
    {
        var list = new List<MealMenuItem>();
        try
        {
            var menu = rt.Menu;
            if (menu == null) return list;
            for (int i = 0; i < menu.Count; i++)
            {
                var mi = menu[i];
                if (mi != null) list.Add(mi);
            }
        }
        catch { }
        return list;
    }

    private static (int MinCents, int MaxCents) ComputePriceRangeCents(Venue venue, ItemType? meal, int fallbackCurrentCents)
    {
        int min = meal != null && meal.MinMealPrice > 0 ? meal.MinMealPrice : 100;
        int max = 0;
        if (meal != null && meal.MaxMealPrice > 0)
        {
            float mult = 1f;
            try { mult = Math.Max(0.1f, venue.GetPriceMultiplier()); } catch { }
            max = (int)(meal.MaxMealPrice * mult / 100f) * 100;
        }

        if (max < min)
        {
            max = Math.Max(min, fallbackCurrentCents > 0 ? fallbackCurrentCents * 2 : min);
        }

        return (min, max);
    }

    private (List<MenuItemSnapshot> Items, HashSet<IntPtr> MenuIngredients) CollectMenuSnapshots(
        Venue venue,
        VenueAreaGhost rt,
        List<MealMenuItem> menuItems,
        List<(DemographicGroup Group, float Share)> demoGroups,
        Il2CppSystem.Collections.Generic.HashSet<int>? locPrefs,
        bool usePriceAdvisor,
        float targetSat)
    {
        var snapshots = new List<MenuItemSnapshot>();
        var ingredientPtrs = new HashSet<IntPtr>();
        var ranges = new Dictionary<IntPtr, (int, int)>();

        foreach (var item in menuItems)
        {
            try
            {
                ranges[item.Pointer] = ComputePriceRangeCents(venue, item.Meal, item.Price);
            }
            catch { }
        }

        Dictionary<IntPtr, int>? plannedPrices = usePriceAdvisor
            ? _priceAdvisor.TryComputeMenuPlan(venue, menuItems, ranges, targetSat)
            : null;

        foreach (var item in menuItems)
        {
            try
            {
                var recipe = item.GetRecipe(venue) ?? item.Recipe;
                var meal = item.Meal;
                string name = meal?.Name ?? (recipe != null && recipe.Output.type != null ? recipe.Output.type.Name ?? "Item" : "Item");
                bool isDrink = meal != null && meal.IsDrink;
                var (minPrice, maxPrice) = ranges.TryGetValue(item.Pointer, out var r)
                    ? r
                    : ComputePriceRangeCents(venue, meal, item.Price);
                int orders = 0;
                try
                {
                    if (rt.RecentReceipts != null && meal != null && rt.RecentReceipts.ContainsKey(meal))
                        orders = rt.RecentReceipts[meal];
                }
                catch { }

                string supplyState = "Nominal";
                try
                {
                    if (recipe != null)
                        supplyState = rt.GetCurrentSupplyState(recipe).ToString();
                }
                catch { }

                if (recipe?.Inputs != null)
                {
                    for (int k = 0; k < recipe.Inputs.Length; k++)
                    {
                        var inp = recipe.Inputs[k];
                        if (inp?.DefaultItem != null)
                            ingredientPtrs.Add(inp.DefaultItem.Pointer);
                    }
                }

                MenuItemSnapshot? snap = null;
                if (usePriceAdvisor)
                {
                    int forced = plannedPrices != null && plannedPrices.TryGetValue(item.Pointer, out int pp) ? pp : -1;
                    snap = _priceAdvisor.TryEvaluateMenuItem(venue, item, menuItems, minPrice, maxPrice, item.Price, name, isDrink, orders, supplyState, forced);
                }

                if (snap == null && recipe != null)
                {
                    float currentSat = PriceAdvisorBridge.EvaluateNativeRecipeScore(demoGroups, locPrefs, recipe, item.Price);
                    int coinPrice = PriceAdvisorBridge.ToCoins(item.Price);
                    snap = new MenuItemSnapshot
                    {
                        Name = name,
                        IsDrink = isDrink,
                        CurrentPrice = coinPrice,
                        SuggestedPrice = coinPrice,
                        PriceSource = "NativeFallback",
                        CurrentSatisfaction = currentSat,
                        SuggestedSatisfaction = currentSat,
                        OrdersCount = orders,
                        SupplyState = supplyState
                    };
                }

                if (snap != null) snapshots.Add(snap);
            }
            catch (Exception ex)
            {
                LogSectionError("CollectMenuSnapshots", ex);
            }
        }

        return (snapshots, ingredientPtrs);
    }

    private static List<DemographicGroupSnapshot> BuildDemographicSnapshots(
        VenueAreaGhost rt,
        List<(DemographicGroup Group, float Share)> rawGroups,
        List<MenuItemSnapshot> menuSnapshots)
    {
        var result = new List<DemographicGroupSnapshot>();
        foreach (var (group, share) in rawGroups)
        {
            string name = Safe(() => group.Name, "Group");
            float pop = 0f;
            try
            {
                if (rt.Popularity != null && rt.Popularity.ContainsKey(group))
                    pop = rt.Popularity[group];
            }
            catch { }

            float satSum = 0f;
            int satCount = 0;
            foreach (var mi in menuSnapshots)
            {
                foreach (var gs in mi.GroupScores)
                {
                    if (string.Equals(gs.GroupName, name, StringComparison.OrdinalIgnoreCase))
                    {
                        satSum += gs.ScoreNow;
                        satCount++;
                    }
                }
            }

            result.Add(new DemographicGroupSnapshot
            {
                Name = name,
                Share = share,
                LikeStyle = group.likeStyle.ToString(),
                DislikeStyle = group.dislikeStyle.ToString(),
                MenuSatisfaction = satCount > 0 ? satSum / satCount : 0f,
                Popularity = pop
            });
        }

        return result;
    }

    private List<RecommendedRecipeSnapshot> CollectRecommendedNewRecipes(
        Venue venue,
        VenueAreaGhost rt,
        List<MealMenuItem> activeMenu,
        HashSet<IntPtr> menuIngredients,
        List<(DemographicGroup Group, float Share)> demoGroups,
        Il2CppSystem.Collections.Generic.HashSet<int>? locPrefs,
        bool usePriceAdvisor)
    {
        var candidates = new List<RecommendedRecipeSnapshot>();
        try
        {
            var db = MealDatabase.Instance;
            if (db == null || db.knownRecipes == null) return candidates;

            var activeDefPtrs = new HashSet<IntPtr>();
            foreach (var mi in activeMenu)
            {
                if (mi.RecipeDefinition != null)
                    activeDefPtrs.Add(mi.RecipeDefinition.Pointer);
            }

            // Cap candidate scan to keep UI refresh snappy on the main thread.
            int checkedCount = 0;
            for (int i = 0; i < db.knownRecipes.Count && checkedCount < 25; i++)
            {
                try
                {
                    var def = db.knownRecipes[i];
                    if (def == null || def.Disabled) continue;
                    if (activeDefPtrs.Contains(def.Pointer)) continue;

                    var recipe = def.GetRecipe(venue) ?? def.Recipe;
                    var outputItem = def.Output.type ?? (recipe != null ? recipe.Output.type : null);
                    if (recipe == null || outputItem == null) continue;

                    checkedCount++;
                    string name = outputItem.Name ?? "Recipe";
                    bool isDrink = def.Drink || outputItem.IsDrink;
                    var (minPrice, maxPrice) = ComputePriceRangeCents(venue, outputItem, 0);

                    int shared = 0;
                    if (recipe.Inputs != null)
                    {
                        for (int k = 0; k < recipe.Inputs.Length; k++)
                        {
                            var inp = recipe.Inputs[k];
                            if (inp?.DefaultItem != null && menuIngredients.Contains(inp.DefaultItem.Pointer))
                                shared++;
                        }
                    }

                    RecommendedRecipeSnapshot? rec = null;
                    if (usePriceAdvisor)
                    {
                        rec = _priceAdvisor.TryEvaluateCandidateRecipe(venue, recipe, name, isDrink, minPrice, maxPrice, activeMenu, shared);
                    }

                    if (rec == null)
                    {
                        int midPrice = (minPrice + maxPrice) / 2;
                        float sat = PriceAdvisorBridge.EvaluateNativeRecipeScore(demoGroups, locPrefs, recipe, midPrice);
                        double estProfit = Math.Max(0, midPrice - def.IngredientsPrice);
                        rec = new RecommendedRecipeSnapshot
                        {
                            Name = name,
                            IsDrink = isDrink,
                            SuggestedPrice = PriceAdvisorBridge.ToCoins(midPrice),
                            EstimatedProfit = PriceAdvisorBridge.ToCoinsDouble(estProfit),
                            Satisfaction = sat,
                            SharedIngredientsCount = shared,
                            Source = "NativeFallback"
                        };
                    }

                    candidates.Add(rec);
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectRecommendedNewRecipes", ex);
        }

        return candidates
            .OrderByDescending(c => c.Satisfaction * 0.6 + c.EstimatedProfit * 0.4 + c.SharedIngredientsCount * 3.0)
            .Take(5)
            .ToList();
    }

    private LevelRequirementsSnapshot? CollectNextLevelRequirements(VenueAreaGhost rt)
    {
        try
        {
            var next = rt.NextLevelData;
            if (next == null) return null;

            return new LevelRequirementsSnapshot
            {
                TargetLevel = rt.CurrentLevel + 1,
                RequiredMealsServed = next.mealsServed != null && next.mealsServed.HasValue ? next.mealsServed.Value : null,
                RequiredAvgReviews = next.avgReviews != null && next.avgReviews.HasValue ? NormalizeStarScore(next.avgReviews.Value) : null,
                RequiredTables = next.numTables != null && next.numTables.HasValue ? next.numTables.Value : null,
                RequiredChairs = next.numChairs != null && next.numChairs.HasValue ? next.numChairs.Value : null,
                RequiredAppliances = next.numAppliances != null && next.numAppliances.HasValue ? next.numAppliances.Value : null,
                RequiredStaff = next.numStaff != null && next.numStaff.HasValue ? next.numStaff.Value : null,
                RequiredNormalStorage = next.numNormalStorage != null && next.numNormalStorage.HasValue ? next.numNormalStorage.Value : null,
                RequiredFridgeStorage = next.numFridgeStorage != null && next.numFridgeStorage.HasValue ? next.numFridgeStorage.Value : null
            };
        }
        catch (Exception ex)
        {
            LogSectionError("CollectNextLevelRequirements", ex);
            return null;
        }
    }

    private static int SafeGetCurrentDay()
    {
        try { return Math.Max(1, TimeOfDayManager.GameplayGameDay); }
        catch { return 1; }
    }

    private static string SafeGetVenueName(Venue venue)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(venue.EntryName)) return venue.EntryName;
            return venue.name ?? "Venue";
        }
        catch { return "Venue"; }
    }

    private static string SafeGetDistrictName(Venue venue)
    {
        try
        {
            if (venue.Location != null && !string.IsNullOrWhiteSpace(venue.Location.DisplayName))
                return venue.Location.DisplayName;
        }
        catch { }
        return "District";
    }

    private static float NormalizeStarScore(float raw)
    {
        if (raw <= 0f) return 0f;
        // If a game metric is stored on 0..100 scale, normalize to 0..5.
        if (raw > 5.5f) return Math.Clamp(raw / 20f, 0f, 5f);
        return Math.Clamp(raw, 0f, 5f);
    }

    private static float NormalizeCleanliness(float raw)
        => raw > 1.5f ? Math.Clamp(raw / 100f, 0f, 1f) : Math.Clamp(raw, 0f, 1f);

    private void LogSectionError(string section, Exception ex)
    {
        if (_loggedSectionErrors.Add(section))
        {
            _log.LogWarning($"Collector section '{section}' failed: {ex.Message}");
        }
    }

    private static T Safe<T>(Func<T> fn, T fallback)
    {
        try { return fn(); }
        catch { return fallback; }
    }
}
