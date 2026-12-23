using MapService.DTOs;
using System.Text.Json;

namespace MapService.Classes
{
    public class ItemSettings
    {
        public required HashSet<string> WhitelistedItems { get; init; }
        public required HashSet<string> WhitelistedGroups { get; init; }
        public required HashSet<string> WhitelistedMaterials { get; init; }
        public required HashSet<string> WhitelistedCategories { get; init; }

        public required HashSet<string> BlacklistedItems { get; init; }
        public required HashSet<string> BlacklistedGroups { get; init; }
        public required HashSet<string> BlacklistedMaterials { get; init; }
        public required HashSet<string> BlacklistedCategories { get; init; }

        public Dictionary<string, int> GroupCounts { get; } = new();
        public Dictionary<string, int> MaterialCounts { get; } = new();
        public Dictionary<string, int> CategoryCounts { get; } = new();

        public int MaxItemsPerGroup { get; init; }
        public int MaxItemsPerMaterial { get; init; }
        public int MaxItemsPerCategory { get; init; }

        public bool MustPassAllWhitelists { get; init; }
        public bool MustPassAllBlacklists { get; init; }
    }

    public static class Items
    {
        private static (string? Difficulty, List<string>? Errors) GetRandomDifficulty(SettingsDto settings,
            Random random, List<string> availableDifficulties, List<string>? excludedDifficulties = null)
        {
            excludedDifficulties ??= new List<string>();
            var allowedDifficultiesForCell = availableDifficulties
                .Where(d => settings.Difficulties!.Contains(d)
                            && !excludedDifficulties.Contains(d))
                .ToList();

            if (allowedDifficultiesForCell.Count == 0)
                return (null,
                [
                    "Cannot create bingo board with current constraints! (Less items that meet the requirements than cells on the bingo board)"
                ]);

            return (allowedDifficultiesForCell[random.Next(allowedDifficultiesForCell.Count)], null);
        }

        private static (string? Difficulty, List<string>? Errors) GetItemDifficulty(SettingsDto settings, Random random,
            List<int> randomColumnOrder, List<BingoItemDto> baseCandidates,
            Dictionary<int, List<int>> ringDifficultyMap, int row, int column)
        {
            var availableDifficulties = baseCandidates
                .Select(i => i.Difficulty)
                .Distinct()
                .OrderBy(d => Constraints.DifficultyOrder.IndexOf(d))
                .ToList();

            if (settings.PlacementMode == "random")
                return GetRandomDifficulty(settings, random, availableDifficulties);

            string difficulty;
            int maxDistance = settings.GridSize!.Value / 2;
            int ring = maxDistance - Math.Max(Math.Abs(row - maxDistance), Math.Abs(column - maxDistance));

            var possibleIndexes = ringDifficultyMap[ring]
                .Where(i => availableDifficulties.Contains(Constraints.DifficultyOrder[i]))
                .ToList();

            bool isCenter = ring == maxDistance;
            if (isCenter || settings.PlacementMode is "circular" or "flipped")
            {
                if (possibleIndexes.Count == 0)
                    return (null,
                    [
                        "Cannot create bingo board with current constraints! (Less items that meet the requirements than cells on the bingo board)"
                    ]);

                int chosenIndex = possibleIndexes[random.Next(possibleIndexes.Count)];
                difficulty = Constraints.DifficultyOrder[chosenIndex];
            }
            else if (settings.PlacementMode == "lines")
            {
                var highestDifficulty = settings.Difficulties!.Last();
                var secondHighestDifficulty = settings.Difficulties!.Count >= 2
                    ? settings.Difficulties![^2]
                    : highestDifficulty;

                if (column == randomColumnOrder[row])
                    difficulty = secondHighestDifficulty;
                else
                {
                    var excludedDifficulties = new List<string>();
                    if (settings.Difficulties.Count >= 3)
                        excludedDifficulties.Add(secondHighestDifficulty);
                    if (settings.Difficulties.Count >= 2)
                        excludedDifficulties.Add(highestDifficulty);

                    var (randomDifficulty, errors) =
                        GetRandomDifficulty(settings, random, availableDifficulties, excludedDifficulties);

                    if (errors is not null)
                        return (null, errors);
                    if (randomDifficulty is null)
                        return (null, ["Couldn't determine difficulties!"]);

                    difficulty = randomDifficulty;
                }
            }
            else
            {
                return (null, ["Placement mode must be 'random', 'circular', 'flipped' or 'lines'."]);
            }

            return (difficulty, null);
        }

        private static HashSet<string> ToSet(List<string>? values)
        {
            return new HashSet<string>(values ?? [], StringComparer.OrdinalIgnoreCase);
        }

        private static List<bool> GetListMatches(BingoItemDto item, HashSet<string> items,
            HashSet<string> materials, HashSet<string> groups, HashSet<string> categories)
        {
            var matches = new List<bool>();

            if (items.Count > 0)
                matches.Add(items.Contains(item.Id) || items.Contains(item.Name));

            if (materials.Count > 0 && !string.IsNullOrEmpty(item.Material))
                matches.Add(materials.Contains(item.Material));

            if (groups.Count > 0)
                matches.Add(item.Groups.Any(groups.Contains));

            if (categories.Count > 0)
                matches.Add(item.Categories.Any(categories.Contains));

            return matches;
        }

        private static bool PassesWhitelists(BingoItemDto item, ItemSettings itemSettings)
        {
            var matches = GetListMatches(item, itemSettings.WhitelistedItems, itemSettings.WhitelistedMaterials,
                itemSettings.WhitelistedGroups, itemSettings.WhitelistedCategories);

            if (matches.Count == 0)
                return true;

            return itemSettings.MustPassAllWhitelists
                ? matches.All(x => x)
                : matches.Any(x => x);
        }

        private static bool PassesBlacklists(BingoItemDto item, ItemSettings itemSettings)
        {
            var matches = GetListMatches(item, itemSettings.BlacklistedItems, itemSettings.BlacklistedMaterials,
                itemSettings.BlacklistedGroups, itemSettings.BlacklistedCategories);

            if (matches.Count == 0)
                return true;

            return itemSettings.MustPassAllBlacklists
                ? !matches.All(x => x)
                : !matches.Any(x => x);
        }

        private static List<BingoItemDto> GetAllowedItems(List<BingoItemDto> bingoItems, ItemSettings itemSettings,
            SettingsDto settings)
        {
            return bingoItems
                .Where(item => item.Difficulty != "unobtainable")
                .Where(item => GameVersion.VersionIsSmallerOrEqual(settings.GameVersion!, item.Version))
                .Where(item => PassesWhitelists(item, itemSettings))
                .Where(item => PassesBlacklists(item, itemSettings))
                .ToList();
        }

        private static (List<BingoItemDto>? BaseCandidates, List<string>? Errors) GetBaseCandidates(
            List<BingoItemDto> allowedItems, ItemSettings itemSettings, HashSet<string> selectedItems)
        {
            var baseCandidates = allowedItems
                // Duplicates
                .Where(item => !selectedItems.Contains(item.Name))
                // Group / Material / Category count
                .Where(item =>
                {
                    bool groupOk = itemSettings.MaxItemsPerGroup == 0 || item.Groups.All(g =>
                        itemSettings.GroupCounts.GetValueOrDefault(g, 0) < itemSettings.MaxItemsPerGroup);
                    bool materialOk = itemSettings.MaxItemsPerMaterial == 0 ||
                                      string.IsNullOrEmpty(item.Material) ||
                                      itemSettings.MaterialCounts.GetValueOrDefault(item.Material, 0) <
                                      itemSettings.MaxItemsPerMaterial;
                    bool categoryOk = itemSettings.MaxItemsPerCategory == 0 || item.Categories.All(c =>
                        itemSettings.CategoryCounts.GetValueOrDefault(c, 0) < itemSettings.MaxItemsPerCategory);
                    return groupOk && materialOk && categoryOk;
                })
                .ToList();
            if (baseCandidates.Count == 0)
                return (null,
                [
                    "Cannot create bingo board with current constraints! (Less items that meet the requirements than cells on the bingo board)"
                ]);

            return (baseCandidates, null);
        }

        private static (Dictionary<int, List<int>>? RingDifficultyMap, List<string>? Errors) CalculateRingDifficultyMap(
            SettingsDto settings)
        {
            Dictionary<int, List<int>> ringDifficultyMap = new();
            var allowedIndexes = settings.Difficulties!
                .Select(d => Constraints.DifficultyOrder.IndexOf(d))
                .Where(i => i >= 0)
                .Distinct()
                .OrderBy(i => i)
                .ToList();

            if (allowedIndexes.Count == 0)
                return (null, ["No valid difficulties provided."]);

            int minIndex = allowedIndexes.Min();
            int maxIndex = allowedIndexes.Max();
            int maxDistance = settings.GridSize!.Value / 2;
            int difficultyOffset = settings.Constraints?.DifficultyOffset ?? 0;

            for (int r = 0; r <= maxDistance; r++)
            {
                bool isCenter = r == maxDistance;
                if (isCenter)
                {
                    int centerIndex = Math.Clamp(
                        settings.PlacementMode is "flipped"
                            ? minIndex - difficultyOffset // easiest in center
                            : maxIndex + difficultyOffset, // hardest in center,
                        0, Constraints.DifficultyOrder.Count - 1
                    );
                    ringDifficultyMap[r] = new List<int> { centerIndex };
                }
                else
                {
                    double fractionStart = (double)r / maxDistance;
                    double fractionEnd = (double)(r + 1) / maxDistance;

                    int startIdx, endIdx;
                    if (settings.PlacementMode is "flipped")
                    {
                        startIdx = allowedIndexes.Count - 1 -
                                   (int)Math.Ceiling(fractionEnd * (allowedIndexes.Count - 1));
                        endIdx = allowedIndexes.Count - 1 -
                                 (int)Math.Floor(fractionStart * (allowedIndexes.Count - 1));
                    }
                    else // flipped
                    {
                        startIdx = (int)Math.Floor(fractionStart * (allowedIndexes.Count - 1));
                        endIdx = (int)Math.Ceiling(fractionEnd * (allowedIndexes.Count - 1));
                    }

                    startIdx = Math.Clamp(startIdx, 0, allowedIndexes.Count - 1);
                    endIdx = Math.Clamp(endIdx, 0, allowedIndexes.Count - 1);

                    ringDifficultyMap[r] = allowedIndexes
                        .Skip(Math.Min(startIdx, endIdx))
                        .Take(Math.Abs(endIdx - startIdx) + 1)
                        .ToList();
                }
            }

            return (ringDifficultyMap, null);
        }

        private static (List<ResponseItemDto>? Items, List<string>? Errors) GetGridItems(List<BingoItemDto> bingoItems,
            ItemSettings itemSettings, SettingsDto settings, Dictionary<int, List<int>> ringDifficultyMap)
        {
            var allowedItems = GetAllowedItems(bingoItems, itemSettings, settings);
            var items = new List<ResponseItemDto>();
            var selectedItems = new HashSet<string>();
            var random = Random.Shared;
            var randomColumnOrder = Enumerable.Range(0, settings.GridSize!.Value)
                .OrderBy(_ => random.Next())
                .ToList();

            for (int row = 0; row < settings.GridSize; row++)
            {
                for (int column = 0; column < settings.GridSize; column++)
                {
                    // item selection
                    var (baseCandidates, baseCandidateErrors) = GetBaseCandidates(
                        allowedItems, itemSettings, selectedItems);

                    if (baseCandidateErrors is not null)
                        return (null, baseCandidateErrors);
                    if (baseCandidates is null)
                        return (null, ["Couldn't determine board items!"]);

                    // Difficulty
                    var (difficulty, itemDifficultyErrors) = GetItemDifficulty(settings, random,
                        randomColumnOrder, baseCandidates, ringDifficultyMap, row, column);

                    if (itemDifficultyErrors is not null)
                        return (null, itemDifficultyErrors);
                    if (difficulty is null)
                        return (null, ["Couldn't determine difficulties!"]);

                    var itemList = baseCandidates
                        .Where(item => item.Difficulty == difficulty)
                        .ToList();

                    BingoItemDto selectedItem = itemList[random.Next(itemList.Count)];
                    selectedItems.Add(selectedItem.Name);

                    // Update group / material / category counts
                    foreach (var g in selectedItem.Groups)
                        itemSettings.GroupCounts[g] = itemSettings.GroupCounts.GetValueOrDefault(g, 0) + 1;
                    foreach (var c in selectedItem.Categories)
                        itemSettings.CategoryCounts[c] = itemSettings.CategoryCounts.GetValueOrDefault(c, 0) + 1;
                    if (!string.IsNullOrEmpty(selectedItem.Material))
                        itemSettings.MaterialCounts[selectedItem.Material] =
                            itemSettings.MaterialCounts.GetValueOrDefault(selectedItem.Material, 0) + 1;

                    var completed = settings.Teams!.ToDictionary(t => t.Name, _ => false);

                    items.Add(new ResponseItemDto
                    {
                        Row = row,
                        Column = column,
                        Id = selectedItem.Id,
                        Name = selectedItem.Name,
                        Sprite = selectedItem.Sprite,
                        Difficulty = selectedItem.Difficulty,
                        CompletedStatus = completed
                    });
                }
            }

            return (items, null);
        }

        public static (bool Success, List<ResponseItemDto>? Items, List<string>? Errors) GenerateItems(
            SettingsDto settings, List<BingoItemDto> bingoItems)
        {
            var constraints = settings.Constraints ?? new ConstraintsDto();

            // item Settings
            var itemSettings = new ItemSettings
            {
                WhitelistedItems = ToSet(constraints.WhitelistedItems),
                WhitelistedGroups = ToSet(constraints.WhitelistedGroups),
                WhitelistedMaterials = ToSet(constraints.WhitelistedMaterials),
                WhitelistedCategories = ToSet(constraints.WhitelistedCategories),

                BlacklistedItems = ToSet(constraints.BlacklistedItems),
                BlacklistedGroups = ToSet(constraints.BlacklistedGroups),
                BlacklistedMaterials = ToSet(constraints.BlacklistedMaterials),
                BlacklistedCategories = ToSet(constraints.BlacklistedCategories),

                MaxItemsPerGroup = constraints.MaxItemsPerGroup ?? 1,
                MaxItemsPerMaterial = constraints.MaxItemsPerMaterial ?? 1,
                MaxItemsPerCategory = constraints.MaxItemsPerCategory ?? 0,

                MustPassAllWhitelists = constraints.MustPassAllWhitelists ?? false,
                MustPassAllBlacklists = constraints.MustPassAllBlacklists ?? false
            };

            switch (settings.GameMode!.ToLower())
            {
                case "bingo":
                case "lockout":
                    var (ringDifficultyMap, ringDifficultyErrors) =
                        CalculateRingDifficultyMap(settings);

                    if (ringDifficultyErrors is not null)
                        return (false, null, ringDifficultyErrors);
                    if (ringDifficultyMap is null)
                        return (false, null, ["Couldn't calculate ring difficulty map!"]);

                    var (gridItems, gridItemErrors) =
                        GetGridItems(bingoItems, itemSettings, settings, ringDifficultyMap);

                    if (gridItemErrors is not null)
                        return (false, null, gridItemErrors);
                    if (gridItems is null)
                        return (false, null, ["Couldn't generate grid items!"]);

                    return (true, gridItems, null);
                default:
                    return (false, null,
                        [$"Item generation failed. Unknown game mode '{settings.GameMode}' provided."]);
            }
        }
    }
}
