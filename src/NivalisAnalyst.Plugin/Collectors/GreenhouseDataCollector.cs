using BepInEx.Logging;
using Nivalis;
using Nivalis.GhostSystem.CustomerLoop;
using Nivalis.InventorySystem;
using Nivalis.UI.Greenhouse;
using NivalisAnalyst.Core.Models;
using NivalisAnalyst.Plugin.Integrations;

namespace NivalisAnalyst.Plugin.Collectors;

/// <summary>
/// Collects GreenhouseSnapshot DTOs strictly on the Unity main thread and cross-references active venue menus.
/// </summary>
public sealed class GreenhouseDataCollector
{
    private readonly ManualLogSource _log;
    private readonly GameDataCollector _venueCollector;
    private readonly HashSet<string> _loggedSectionErrors = new(StringComparer.OrdinalIgnoreCase);

    public GreenhouseDataCollector(ManualLogSource log, GameDataCollector venueCollector)
    {
        _log = log;
        _venueCollector = venueCollector;
    }

    public List<Greenhouse> GetPlayerGreenhouses()
    {
        var result = new List<Greenhouse>();
        try
        {
            var il2cppList = new Il2CppSystem.Collections.Generic.List<Greenhouse>();
            GreenhouseConsoleUI.GetNavigableGreenhouses(il2cppList);
            for (int i = 0; i < il2cppList.Count; i++)
            {
                var gh = il2cppList[i];
                if (gh != null) result.Add(gh);
            }

            if (result.Count > 0)
                return result;
        }
        catch (Exception ex)
        {
            LogSectionError("GetNavigableGreenhouses", ex);
        }

        // Fallback: GreenhouseManager array filtered by ownership.
        try
        {
            var gm = GreenhouseManager.Instance;
            if (gm == null || gm.Greenhouses == null)
                return result;

            for (int i = 0; i < gm.Greenhouses.Length; i++)
            {
                var gh = gm.Greenhouses[i];
                if (gh == null) continue;
                var rt = gh.RuntimeData;
                if (rt != null && rt.ownershipType != OwnershipType.None)
                {
                    result.Add(gh);
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("GetPlayerGreenhousesFallback", ex);
        }

        return result;
    }

    public GreenhouseSnapshot? Collect(Greenhouse? gh, bool logSummary = false)
    {
        if (gh == null) return null;

        try
        {
            var rt = gh.RuntimeData;
            var gm = GreenhouseManager.Instance;
            if (rt == null || gm == null) return null;

            int currentDay = Safe(() => Math.Max(1, TimeOfDayManager.GameplayGameDay), 1);
            string name = Safe(() => rt.GetNameWithDistrict(), "") is string n && !string.IsNullOrWhiteSpace(n)
                ? n
                : Safe(() => gh.name ?? "Greenhouse", "Greenhouse");

            int farmingLevel = ResolveFarmingLevel(gm);
            bool condUnlocked = Safe(() => gm.IsConditionsSetupUnlocked(), false);
            bool upgradesUnlocked = Safe(() => gm.IsFarmingUpgradesUnlocked(), false);

            var (ownedCount, totalCount, nextPrice) = CollectGreenhouseOwnershipStats(gm);
            var (normUsed, normCap, fridgeUsed, fridgeCap) = CollectStorage(rt);

            var availableModules = CollectModuleCatalog(gm, farmingLevel);
            var moduleSnapshots = CollectInstalledModules(rt, gm);
            var upgradeSnapshots = CollectUpgrades(gm, rt, farmingLevel);
            var plantCatalog = CollectPlantCatalog(gm, rt);

            var growingCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in moduleSnapshots)
            {
                if (m.IsPlanted && !string.IsNullOrWhiteSpace(m.PlantedCropName))
                {
                    growingCounts.TryGetValue(m.PlantedCropName, out int c);
                    growingCounts[m.PlantedCropName] = c + 1;
                }
            }

            var (demands, venuesNotUsingStock) = CollectVenueCropDemands(rt, growingCounts);

            var snapshot = new GreenhouseSnapshot
            {
                GreenhouseId = gh.Pointer.ToString("X"),
                GreenhouseName = name,
                CurrentDay = currentDay,
                OwnedGreenhousesCount = ownedCount,
                TotalGreenhousesInGame = totalCount,
                NextAvailableGreenhousePrice = nextPrice,
                FarmingLevel = farmingLevel,
                ConditionsSetupUnlocked = condUnlocked,
                UpgradesUnlocked = upgradesUnlocked,
                HasConsole = Safe(() => rt.HasConsole, true),
                Temperature = NormalizeEnvMetric(Safe(() => rt.Temperature, 0f)),
                Humidity = NormalizeEnvMetric(Safe(() => rt.Humidity, 0f)),
                Brightness = NormalizeEnvMetric(Safe(() => rt.Brightness, 0f)),
                CompostingMachinesCount = rt.compostingMachines != null ? rt.compostingMachines.Count : 0,
                HasCompost = rt.hasCompost,
                CompostSpeedBonus = Safe(() => rt.CalculateCompostSpeedBonus(), 0f),
                UpgradeYieldBonus = Safe(() => rt.CalculateUpgradeModulesYieldBonus(), 0f),
                UpgradeSpeedBonus = Safe(() => rt.CalculateUpgradeModulesSpeedBonus(), 0f),
                ExperienceYieldBonus = Safe(() => rt.CalculateExperienceYieldBonus(), 0f),
                ExperienceSpeedBonus = Safe(() => rt.CalculateExperienceGrowthSpeedBonus(), 0f),
                DailyCost = Safe(() => (float)rt.DailyCost, 0f),
                StorageNormalUsed = normUsed,
                StorageNormalCapacity = normCap,
                StorageFridgeUsed = fridgeUsed,
                StorageFridgeCapacity = fridgeCap,
                Modules = moduleSnapshots,
                AvailableModuleTypes = availableModules,
                Upgrades = upgradeSnapshots,
                PlantCatalog = plantCatalog,
                VenueCropDemands = demands,
                VenuesNotUsingGreenhouseStock = venuesNotUsingStock
            };

            if (logSummary)
            {
                _log.LogInfo($"Greenhouse snapshot '{snapshot.GreenhouseName}' Day {snapshot.CurrentDay}: " +
                             $"farmLv={snapshot.FarmingLevel}, modules={snapshot.Modules.Count}, " +
                             $"venueCrops={snapshot.VenueCropDemands.Count}, upgrades={snapshot.Upgrades.Count(u => u.IsOwned)}/{snapshot.Upgrades.Count}, " +
                             $"fridge={snapshot.StorageFridgeUsed}/{snapshot.StorageFridgeCapacity}.");
            }

            return snapshot;
        }
        catch (Exception ex)
        {
            _log.LogError($"Failed to collect greenhouse snapshot: {ex}");
            return null;
        }
    }

    private static float NormalizeEnvMetric(float raw)
        => raw > 0f && raw <= 1.01f ? raw * 100f : raw;

    private static int ResolveFarmingLevel(GreenhouseManager gm)
    {
        int highest = 1;
        for (int lv = 1; lv <= 20; lv++)
        {
            try
            {
                if (gm.IsSkillLevelUnlocked(lv)) highest = lv;
                else break;
            }
            catch
            {
                break;
            }
        }
        return highest;
    }

    private (int Owned, int Total, int NextPrice) CollectGreenhouseOwnershipStats(GreenhouseManager gm)
    {
        int owned = 0;
        int total = 0;
        int nextPrice = int.MaxValue;

        try
        {
            var all = gm.Greenhouses;
            if (all != null)
            {
                total = all.Length;
                for (int i = 0; i < all.Length; i++)
                {
                    var g = all[i];
                    var rt = g?.RuntimeData;
                    if (rt == null) continue;
                    if (rt.ownershipType != OwnershipType.None)
                    {
                        owned++;
                    }
                    else
                    {
                        int price = PriceAdvisorBridge.ToCoins(Safe(() => rt.CalculateBuyPrice(), 0));
                        if (price > 0 && price < nextPrice) nextPrice = price;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectGreenhouseOwnershipStats", ex);
        }

        return (Math.Max(1, owned), Math.Max(1, total), nextPrice == int.MaxValue ? 0 : nextPrice);
    }

    private (int NormUsed, int NormCap, int FridgeUsed, int FridgeCap) CollectStorage(GreenhouseAreaGhost rt)
    {
        try
        {
            var inv = rt.StorageInventory;
            if (inv != null)
            {
                return (inv.NormalCount, inv.NormalCapacity, inv.RefridgeratedCount, inv.RefridgeratedCapacity);
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectGreenhouseStorage", ex);
        }
        return (0, 0, 0, 0);
    }

    private List<FarmingModuleCatalogEntry> CollectModuleCatalog(GreenhouseManager gm, int currentFarmingLevel)
    {
        var list = new List<FarmingModuleCatalogEntry>();
        try
        {
            var modules = gm.modules;
            if (modules == null) return list;

            for (int i = 0; i < modules.Length; i++)
            {
                var item = modules[i];
                if (item == null) continue;

                var supported = new List<string>();
                if (item.plants != null)
                {
                    for (int p = 0; p < item.plants.Length; p++)
                    {
                        var plant = item.plants[p];
                        if (plant != null && !string.IsNullOrWhiteSpace(plant.Name))
                            supported.Add(plant.Name);
                    }
                }

                bool locked = Safe(() => gm.IsLockedModule(item), false);
                list.Add(new FarmingModuleCatalogEntry
                {
                    Name = item.Name ?? "Module",
                    BasePrice = PriceAdvisorBridge.ToCoins(item.BasePrice),
                    RequiredFarmingLevel = Math.Max(1, item.requiredFarmingLevel),
                    IsLocked = locked,
                    YieldBonus = item.yieldBonus,
                    GrowthSpeedBonus = item.growthSpeedBonus,
                    SupportedCrops = supported
                });
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectModuleCatalog", ex);
        }

        return list;
    }

    private List<GreenhouseModuleSnapshot> CollectInstalledModules(GreenhouseAreaGhost rt, GreenhouseManager gm)
    {
        var list = new List<GreenhouseModuleSnapshot>();
        try
        {
            var mods = rt.Modules;
            if (mods == null) return list;

            for (int i = 0; i < mods.Count; i++)
            {
                try
                {
                    var m = mods[i].Value;
                    if (m == null) continue;

                    var modItem = m.ModuleType;
                    var supported = new List<string>();
                    if (modItem?.plants != null)
                    {
                        for (int p = 0; p < modItem.plants.Length; p++)
                        {
                            var pl = modItem.plants[p];
                            if (pl != null && !string.IsNullOrWhiteSpace(pl.Name))
                                supported.Add(pl.Name);
                        }
                    }

                    var targetCrop = m.PlantType ?? m.LastPlantType;
                    int seeds = 0;
                    if (targetCrop != null && rt.StorageInventory != null)
                    {
                        try
                        {
                            var playerInv = rt.OwnerInventory != null ? rt.OwnerInventory.TryCast<PlayerInventory>() : null;
                            seeds = m.GetAvailableSeedCount(targetCrop, playerInv, rt);
                        }
                        catch { }
                    }

                    list.Add(new GreenhouseModuleSnapshot
                    {
                        ModuleName = modItem?.Name ?? "Module",
                        PlantedCropName = m.PlantType != null ? m.PlantType.Name ?? "" : "",
                        LastPlantedCropName = m.LastPlantType != null ? m.LastPlantType.Name ?? "" : "",
                        IsPlanted = m.Planted,
                        ReadyForHarvest = m.ReadyForHarvest,
                        GrowthProgress = Math.Clamp(m.Growth, 0f, 1f),
                        AutoHarvest = m.AutoHarvest,
                        AutoPlant = m.AutoPlant,
                        ExpectedYield = Safe(() => rt.CalculateExpectedYield(m), 0f),
                        GrowthSpeedPercent = Safe(() => rt.CalculateGrowthSpeedInPercents(m), 0),
                        ConditionFactor = Math.Clamp(Safe(() => rt.CalculateConditionsGrowthSpeedBonusFactor(m), 1f), 0f, 1f),
                        AvailableSeeds = seeds,
                        SupportedCrops = supported,
                        ModuleYieldBonus = modItem != null ? modItem.yieldBonus : 0f,
                        ModuleSpeedBonus = modItem != null ? modItem.growthSpeedBonus : 0f
                    });
                }
                catch (Exception ex)
                {
                    LogSectionError("CollectSingleModule", ex);
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectInstalledModules", ex);
        }

        return list;
    }

    private List<GreenhouseUpgradeSnapshot> CollectUpgrades(GreenhouseManager gm, GreenhouseAreaGhost rt, int farmingLevel)
    {
        var list = new List<GreenhouseUpgradeSnapshot>();
        try
        {
            var upgrades = gm.Upgrades;
            if (upgrades == null) return list;

            for (int i = 0; i < upgrades.Length; i++)
            {
                var u = upgrades[i];
                if (u == null) continue;
                bool owned = Safe(() => rt.HasUpgrade(u), false);
                bool unlocked = u.RequiredFarmingLevel <= farmingLevel;

                list.Add(new GreenhouseUpgradeSnapshot
                {
                    Name = u.UpgradeName ?? "Upgrade",
                    Description = u.Description ?? "",
                    BuyPrice = PriceAdvisorBridge.ToCoins(u.BuyPrice),
                    YieldBonus = u.YieldBonus,
                    GrowthSpeedBonus = u.GrowthSpeedBonus,
                    RequiredFarmingLevel = u.RequiredFarmingLevel,
                    IsOwned = owned,
                    IsUnlocked = unlocked
                });
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectUpgrades", ex);
        }

        return list;
    }

    private List<PlantCatalogEntry> CollectPlantCatalog(GreenhouseManager gm, GreenhouseAreaGhost rt)
    {
        var list = new List<PlantCatalogEntry>();
        try
        {
            var plants = gm.PlantTypes;
            if (plants == null) return list;

            for (int i = 0; i < plants.Length; i++)
            {
                var p = plants[i];
                if (p == null) continue;

                int stock = 0;
                int seeds = 0;
                try
                {
                    if (rt.StorageInventory != null)
                        stock = rt.StorageInventory.GetItemCount(p);
                }
                catch { }
                try
                {
                    if (p.Seeds != null && rt.StorageInventory != null)
                        seeds = rt.StorageInventory.GetItemCount(p.Seeds);
                }
                catch { }

                list.Add(new PlantCatalogEntry
                {
                    Name = p.Name ?? "Plant",
                    BaseMarketPrice = PriceAdvisorBridge.ToCoins(p.BaseMarketPrice),
                    Yield = Math.Max(1, p.Yield),
                    GrowthDuration = p.GrowthDuration,
                    OptimalTemperature = p.OptimalTemperature,
                    OptimalHumidity = p.OptimalHumidity,
                    OptimalBrightness = p.OptimalLightness,
                    RequiresRefrigeration = p.RequiresRefridgeration,
                    WasHarvestedBefore = Safe(() => gm.WasPlantHarvested(p), false),
                    AvailableSeeds = seeds,
                    StockInGreenhouse = stock
                });
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectPlantCatalog", ex);
        }

        return list;
    }

    private (List<VenueCropDemandSnapshot> Demands, List<string> VenuesWithoutStockLink) CollectVenueCropDemands(
        GreenhouseAreaGhost ghRt,
        Dictionary<string, int> growingCounts)
    {
        var agg = new Dictionary<string, (HashSet<string> Venues, HashSet<string> Dishes, bool LowStock, bool AnyUseGh, int MarketPrice, ItemType? Item)>(StringComparer.OrdinalIgnoreCase);
        var venuesWithoutStock = new List<string>();

        try
        {
            var venues = _venueCollector.GetPlayerVenues();
            var vm = VenueManager.Instance;
            if (vm == null) return (new List<VenueCropDemandSnapshot>(), venuesWithoutStock);

            foreach (var v in venues)
            {
                if (v == null) continue;
                var vrt = vm.GetRuntimeData(v);
                if (vrt == null || vrt.Menu == null) continue;

                string vName = Safe(() => v.EntryName, "Venue");
                bool venueUsesGh = vrt.UseGreenhouseStock;
                bool venueHasAnyPlant = false;

                var lowStockSet = new HashSet<IntPtr>();
                if (vrt._lowStockRecipes != null)
                {
                    for (int ls = 0; ls < vrt._lowStockRecipes.Count; ls++)
                    {
                        var lr = vrt._lowStockRecipes[ls];
                        if (lr?.Output.type != null)
                            lowStockSet.Add(lr.Output.type.Pointer);
                    }
                }

                for (int i = 0; i < vrt.Menu.Count; i++)
                {
                    try
                    {
                        var mi = vrt.Menu[i];
                        if (mi == null) continue;
                        var recipe = mi.GetRecipe(v) ?? mi.Recipe;
                        if (recipe?.Inputs == null) continue;

                        string dishName = mi.Meal?.Name ?? "Dish";
                        bool isLow = mi.Meal != null && lowStockSet.Contains(mi.Meal.Pointer);

                        for (int k = 0; k < recipe.Inputs.Length; k++)
                        {
                            var inp = recipe.Inputs[k];
                            var item = inp?.DefaultItem;
                            if (item == null || !item.IsPlant) continue;

                            venueHasAnyPlant = true;
                            string cropName = item.Name ?? "Crop";
                            if (!agg.TryGetValue(cropName, out var entry))
                            {
                                entry = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase), false, false, PriceAdvisorBridge.ToCoins(item.BaseMarketPrice), item);
                            }

                            entry.Venues.Add(vName);
                            entry.Dishes.Add(dishName);
                            if (isLow) entry.LowStock = true;
                            if (venueUsesGh) entry.AnyUseGh = true;
                            agg[cropName] = entry;
                        }
                    }
                    catch { }
                }

                if (venueHasAnyPlant && !venueUsesGh)
                {
                    venuesWithoutStock.Add(vName);
                }
            }
        }
        catch (Exception ex)
        {
            LogSectionError("CollectVenueCropDemands", ex);
        }

        var result = new List<VenueCropDemandSnapshot>();
        foreach (var (cropName, entry) in agg)
        {
            growingCounts.TryGetValue(cropName, out int growing);
            int stock = 0;
            try
            {
                if (entry.Item != null && ghRt.StorageInventory != null)
                    stock = ghRt.StorageInventory.GetItemCount(entry.Item);
            }
            catch { }

            result.Add(new VenueCropDemandSnapshot
            {
                CropName = cropName,
                UsedInVenuesCount = entry.Venues.Count,
                UsedInDishesCount = entry.Dishes.Count,
                VenueNames = entry.Venues.OrderBy(x => x).ToList(),
                DishNames = entry.Dishes.OrderBy(x => x).ToList(),
                IsLowStockInAnyVenue = entry.LowStock,
                AnyVenueUsesGreenhouseStock = entry.AnyUseGh,
                CurrentlyGrowingCount = growing,
                StockInGreenhouse = stock,
                MarketPrice = entry.MarketPrice
            });
        }

        return (
            result.OrderByDescending(d => d.IsLowStockInAnyVenue).ThenByDescending(d => d.UsedInDishesCount).ThenByDescending(d => d.UsedInVenuesCount).ToList(),
            venuesWithoutStock
        );
    }

    private void LogSectionError(string section, Exception ex)
    {
        if (_loggedSectionErrors.Add(section))
        {
            _log.LogWarning($"Greenhouse collector section '{section}' failed: {ex.Message}");
        }
    }

    private static T Safe<T>(Func<T> fn, T fallback)
    {
        try { return fn(); }
        catch { return fallback; }
    }
}
