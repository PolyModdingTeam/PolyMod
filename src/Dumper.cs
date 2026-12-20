using System.Text.Encodings.Web;
using System.Text.Json;
using Il2CppSystem.Linq;
using Polytopia.Data;
using PolyMod.Json;
using PolytopiaBackendBase.Common;
using UnityEngine;

namespace PolyMod.Managers;

/// <summary>
/// The manager that writes the data of the game to disk as a reference for mod authors.
/// It writes the game logic, the localization, the sprites, the tribe previews, and the prefabs.
/// </summary>
internal static class Dumper
{
    private static readonly JsonSerializerOptions INDENTED = new()
    {
        WriteIndented = true,
    };

    private static readonly JsonSerializerOptions INDENTED_WITH_VECTORS = new()
    {
        WriteIndented = true,
        Converters = { new Vector2Json() },
    };

    private static readonly JsonSerializerOptions LOCALIZATION = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Gets the full path of the folder that contains the dump.
    /// </summary>
    internal static string RootPath => Path.GetFullPath(Plugin.DUMPED_DATA_PATH);

    /// <summary>
    /// Makes the dump folder and writes all parts of the dump.
    /// </summary>
    /// <remarks>
    /// The method calls <see cref="DumpLogic"/>, <see cref="DumpLocalization"/>, <see cref="DumpSprites"/>, <see cref="DumpTribePreviews"/>, and <see cref="DumpPrefabs"/>.
    /// Each of these methods writes an error to the log if it fails, and the next method runs.
    /// </remarks>
    internal static void DumpAll()
    {
        Directory.CreateDirectory(Plugin.DUMPED_DATA_PATH);
        DumpLogic();
        DumpLocalization();
        DumpSprites();
        DumpTribePreviews();
        DumpPrefabs();
    }

    /// <summary>
    /// Writes each version of the game logic data and of the avatar data to <see cref="Plugin.LOGIC_DUMP_PATH"/>.
    /// </summary>
    /// <remarks>
    /// The file names are <c>GameLogicData{version}.json</c> and <c>AvatarData{version}.json</c>.
    /// If an error occurs, the method writes it to the log.
    /// </remarks>
    internal static void DumpLogic()
    {
        try
        {
            Directory.CreateDirectory(Plugin.LOGIC_DUMP_PATH);
            for (int version = 1; version <= VersionManager.GameLogicDataVersion; version++)
            {
                File.WriteAllText(
                    Path.Combine(Plugin.LOGIC_DUMP_PATH, $"GameLogicData{version}.json"),
                    PolytopiaDataManager.provider.LoadGameLogicData(version)
                );
            }
            for (int version = 1; version <= VersionManager.AvatarDataVersion; version++)
            {
                File.WriteAllText(
                    Path.Combine(Plugin.LOGIC_DUMP_PATH, $"AvatarData{version}.json"),
                    PolytopiaDataManager.provider.LoadAvatarData(version)
                );
            }
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Dumping logic failed: {exception}");
        }
    }

    /// <summary>
    /// Writes the localization of the game to <see cref="Plugin.LOCALIZATION_DUMP_PATH"/>.
    /// </summary>
    /// <remarks>
    /// The method uses the first localization source of the game.
    /// For each language, it writes a <c>language_{code}.json</c> file with all terms that have a translation.
    /// For each category, it writes a <c>localization_{category}.csv</c> file.
    /// If an error occurs, the method writes it to the log.
    /// </remarks>
    internal static void DumpLocalization()
    {
        try
        {
            Directory.CreateDirectory(Plugin.LOCALIZATION_DUMP_PATH);
            var source = I2.Loc.LocalizationManager.Sources[0];

            foreach (var language in source.GetLanguages())
            {
                int languageIndex = source.GetLanguageIndex(language);
                Dictionary<string, string> translations = new();
                foreach (var term in source.mTerms)
                {
                    string translation = term.GetTranslation(languageIndex);
                    if (!string.IsNullOrEmpty(translation))
                        translations[term.Term] = translation;
                }
                File.WriteAllText(
                    Path.Combine(
                        Plugin.LOCALIZATION_DUMP_PATH,
                        $"language_{source.mLanguages[languageIndex].Code}.json"
                    ),
                    JsonSerializer.Serialize(translations, LOCALIZATION)
                );
            }

            foreach (var category in source.GetCategories())
            {
                File.WriteAllText(
                    Path.Combine(Plugin.LOCALIZATION_DUMP_PATH, $"localization_{category}.csv"),
                    source.Export_CSV(category)
                );
            }
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Dumping localization failed: {exception}");
        }
    }

    /// <summary>
    /// Writes the sprites of the loaded atlases to <see cref="Plugin.SPRITES_DUMP_PATH"/>.
    /// </summary>
    /// <remarks>
    /// The method uses the atlas list in <c>AtlasData.raw</c> and skips each atlas that is not loaded.
    /// For each atlas, it makes a folder with the atlas name.
    /// It writes each sprite of the atlas as a PNG file in that folder.
    /// It also writes the sprite information of the atlas to <c>sprites_{atlas}.json</c>.
    /// The file names and the keys in the JSON are the sprite names in lowercase, as PolyMod writes and reads all sprite names.
    /// If an error occurs, the method writes it to the log.
    /// </remarks>
    internal static void DumpSprites()
    {
        try
        {
            Directory.CreateDirectory(Plugin.SPRITES_DUMP_PATH);
            SpriteAtlasManager spriteAtlasManager = GameManager.GetSpriteAtlasManager();

            for (int i = 0; i < AtlasData.raw.Count; i++)
            {
                if (spriteAtlasManager.loadedAtlases[i] == null) continue;

                string[] row = AtlasData.raw[i];
                string atlasName = row[0];
                string directory = Path.Combine(Plugin.SPRITES_DUMP_PATH, atlasName);
                Directory.CreateDirectory(directory);

                Dictionary<string, Visual.SpriteInfo> atlasSpriteInfo = new();
                for (int j = 1; j < row.Length; j++)
                {
                    string spriteName = row[j];
                    Sprite sprite = spriteAtlasManager.GetSprite(spriteName, atlasName);
                    if (sprite == null) continue;

                    string dumpName = spriteName.ToLowerInvariant();
                    (byte[] bytes, Visual.SpriteInfo spriteInfo) = Visual.SpriteToPng(sprite);
                    File.WriteAllBytes(Path.Combine(directory, $"{dumpName}.png"), bytes);
                    atlasSpriteInfo[dumpName] = spriteInfo;
                }
                File.WriteAllText(
                    Path.Combine(directory, $"sprites_{atlasName}.json"),
                    JsonSerializer.Serialize(atlasSpriteInfo, INDENTED_WITH_VECTORS)
                );
            }
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Dumping sprites failed: {exception}");
        }
    }

    /// <summary>
    /// Writes the tribe preview map of each tribe to <see cref="Plugin.DUMPED_DATA_PATH"/>.
    /// </summary>
    /// <remarks>
    /// The method uses only the preview of the default skin.
    /// For each tribe that has a preview, it reads the save state of the preview.
    /// It writes the terrain, resource, unit, improvement, and tile effects of each tile to <c>preview_{tribe}.json</c>.
    /// If the method cannot read a save state, it writes a warning and skips that tribe.
    /// If an error occurs, the method writes it to the log.
    /// </remarks>
    internal static void DumpTribePreviews()
    {
        try
        {
            foreach (TribeType type in Enum.GetValues<TribeType>())
            {
                SaveStateData saveStateData = TribePreviewRegistry.GetTribePreviewData(type, SkinType.Default); // TODO: skins
                if (saveStateData == null) continue;

                if (!DiskSerializationHelpers.FromLZ4CompressedByteArray<ClientSerializationWrapper>(
                    saveStateData.byteArray, out ClientSerializationWrapper wrapper, out int _))
                {
                    Plugin.logger.LogWarning($"Dump skipped preview of {type}: save state could not be read");
                    continue;
                }

                List<TribePreviews.PreviewTile> previewTiles = new();
                foreach (var tileData in wrapper.GetCurrentGameState().Map.Tiles)
                {
                    previewTiles.Add(new TribePreviews.PreviewTile
                    {
                        x = tileData.coordinates.x,
                        y = tileData.coordinates.y,
                        terrainType = tileData.terrain,
                        resourceType = tileData.resource != null ? tileData.resource.type : null,
                        unitType = tileData.unit != null ? tileData.unit.type : null,
                        improvementType = tileData.improvement != null ? tileData.improvement.type : null,
                        tileEffects = tileData.effects.ToArray().ToList(),
                    });
                }

                File.WriteAllText(
                    Path.Combine(Plugin.DUMPED_DATA_PATH, $"preview_{type}.json"),
                    JsonSerializer.Serialize(previewTiles, INDENTED)
                );
            }
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Dumping tribe previews failed: {exception}");
        }
    }

    /// <summary>
    /// Writes each unit, improvement, and resource prefab to its own file in <see cref="Plugin.PREFABS_DUMP_PATH"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The files have the names and the formats that the loader reads from a mod, so a mod can use a dumped file as it is:
    /// <c>unitPrefab_{unit}.json</c> in the <see cref="UnitPrefabInfo"/> format, <c>improvementPrefab_{improvement}.json</c> in the
    /// <see cref="ImprovementPrefabInfo"/> format, and <c>resourcePrefab_{resource}.json</c> in the <see cref="ResourcePrefabInfo"/> format.
    /// The name of a unit file also has the tribe when the tribe is not <c>None</c>, and the skin when the skin is not <c>Default</c>.
    /// All the names after the prefix are lowercase.
    /// </para>
    /// <para>
    /// Before it writes, the method deletes the prefab files of an earlier dump, so no file of a prefab that no longer exists stays.
    /// The units, improvements and resources come from <c>PrefabManager</c>.
    /// The method skips each prefab that has no <c>SkinVisualsReference</c>.
    /// It does not write weapon prefabs.
    /// If an error occurs, the method writes it to the log.
    /// </para>
    /// </remarks>
    internal static void DumpPrefabs()
    {
        try
        {
            Directory.CreateDirectory(Plugin.PREFABS_DUMP_PATH);
            foreach (string pattern in new[] { "prefabs*.json", "unitPrefab_*.json", "improvementPrefab_*.json", "resourcePrefab_*.json" })
            {
                foreach (string oldFile in Directory.GetFiles(Plugin.PREFABS_DUMP_PATH, pattern))
                    File.Delete(oldFile);
            }

            HashSet<string> writtenNames = new(StringComparer.OrdinalIgnoreCase);
            int count = 0;

            foreach (PrefabManager.UnitPrefabData unitPrefabData in PrefabManager.instance.unitPrefabs)
            {
                List<VisualPartInfo>? visualParts = CollectVisualParts(unitPrefabData.prefab, unitPrefabData.type);
                if (visualParts == null) continue;

                string name = EnumCache<UnitData.Type>.GetName(unitPrefabData.type);
                if (unitPrefabData.tribe != TribeType.None)
                    name += "_" + EnumCache<TribeType>.GetName(unitPrefabData.tribe);
                if (unitPrefabData.skin != SkinType.Default)
                    name += "_" + EnumCache<SkinType>.GetName(unitPrefabData.skin);

                WritePrefabFile("unitPrefab", name, new UnitPrefabInfo
                {
                    headPositionMarker = GetHeadPositionMarkerName(unitPrefabData.prefab),
                    skinnedKey = new SkinnedKey(unitPrefabData.type, unitPrefabData.tribe, unitPrefabData.skin),
                    visualParts = visualParts,
                }, writtenNames);
                count++;
            }

            foreach (PrefabManager.ImprovementPrefabData improvementPrefabData in PrefabManager.instance.improvementPrefabs)
            {
                List<VisualPartInfo>? visualParts = CollectVisualParts(improvementPrefabData.prefab, improvementPrefabData.type);
                if (visualParts == null) continue;

                WritePrefabFile("improvementPrefab", EnumCache<ImprovementData.Type>.GetName(improvementPrefabData.type), new ImprovementPrefabInfo
                {
                    improvementType = improvementPrefabData.type,
                    visualParts = visualParts,
                }, writtenNames);
                count++;
            }

            foreach (PrefabManager.ResourcePrefabData resourcePrefabData in PrefabManager.instance.resourcePrefabs)
            {
                List<VisualPartInfo>? visualParts = CollectVisualParts(resourcePrefabData.prefab, resourcePrefabData.type);
                if (visualParts == null) continue;

                WritePrefabFile("resourcePrefab", EnumCache<ResourceData.Type>.GetName(resourcePrefabData.type), new ResourcePrefabInfo
                {
                    resourceType = resourcePrefabData.type,
                    visualParts = visualParts,
                }, writtenNames);
                count++;
            }

            // TODO: weapon prefabs. See the history of this file for the old commented-out WeaponPrefabInfo code.

            Plugin.logger.LogInfo($"Dumped {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} prefabs");
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Dumping prefabs failed: {exception}");
        }
    }

    /// <summary>
    /// Writes one prefab info to <c>{prefix}_{name}.json</c> in <see cref="Plugin.PREFABS_DUMP_PATH"/>.
    /// The name is lowercase. If the file name is already used in this dump, the method adds a number to the name.
    /// </summary>
    /// <typeparam name="T">The type of the prefab info.</typeparam>
    /// <param name="prefix">The file name prefix that the loader reads, for example <c>unitPrefab</c>.</param>
    /// <param name="name">The name of the prefab.</param>
    /// <param name="info">The prefab info to write.</param>
    /// <param name="writtenNames">The file names already written in this dump.</param>
    private static void WritePrefabFile<T>(string prefix, string name, T info, HashSet<string> writtenNames)
    {
        string baseName = $"{prefix}_{name.ToLowerInvariant()}";
        string fileName = baseName;
        for (int i = 2; !writtenNames.Add(fileName); i++)
            fileName = $"{baseName}_{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

        File.WriteAllText(
            Path.Combine(Plugin.PREFABS_DUMP_PATH, fileName + ".json"),
            JsonSerializer.Serialize(info, INDENTED_WITH_VECTORS)
        );
    }

    /// <summary>
    /// Gets the value for <see cref="UnitPrefabInfo.headPositionMarker"/> of a unit prefab.
    /// </summary>
    /// <remarks>
    /// The method finds the visual part whose object is the head position marker of the unit, and gives the default sprite name of that part in lowercase.
    /// If the marker is not a visual part object, the method uses the nearest parent of the marker that is a visual part object.
    /// If the unit has no marker, or no visual part contains the marker, the method gives an empty string.
    /// When PolyMod loads the dump, an empty string makes it use the first visual part.
    /// </remarks>
    /// <param name="unit">The unit prefab.</param>
    /// <returns>The default sprite name of the visual part of the head position marker, or an empty string.</returns>
    private static string GetHeadPositionMarkerName(Unit unit)
    {
        Transform? marker = unit.headPositionMarker;
        SkinVisualsReference skinVisualsReference = unit.GetComponent<SkinVisualsReference>();
        if (marker == null || skinVisualsReference == null || skinVisualsReference.visualParts == null)
            return "";

        for (Transform? current = marker; current != null; current = current.parent)
        {
            foreach (var visualPart in skinVisualsReference.visualParts)
            {
                if (visualPart?.visualPart != null && visualPart.visualPart.transform == current)
                    return visualPart.DefaultSpriteName?.ToLowerInvariant() ?? "";
            }
        }
        return "";
    }

    /// <summary>
    /// Gets the descriptions of the visual parts of a prefab.
    /// </summary>
    /// <remarks>
    /// The method skips each visual part that is null or that has no visual part object.
    /// If the prefab has no <c>SkinVisualsReference</c> or no visual parts, the method writes a warning.
    /// </remarks>
    /// <param name="prefab">The prefab to read.</param>
    /// <param name="key">The key of the prefab. The method uses it only in the warning.</param>
    /// <returns>The descriptions of the visual parts, or null if the prefab has no <c>SkinVisualsReference</c> or no visual parts.</returns>
    private static List<VisualPartInfo>? CollectVisualParts(Component prefab, object key)
    {
        SkinVisualsReference skinVisualsReference = prefab.GetComponent<SkinVisualsReference>();
        if (skinVisualsReference == null || skinVisualsReference.visualParts == null)
        {
            Plugin.logger.LogWarning($"Dump skipped {key}: no SkinVisualsReference");
            return null;
        }

        List<VisualPartInfo> visualParts = new();
        foreach (var visualPart in skinVisualsReference.visualParts)
        {
            if (visualPart == null || visualPart.visualPart == null) continue;

            VisualPartInfo visualPartInfo = new();
            visualPartInfo.CopyFromVisualPart(visualPart);
            visualParts.Add(visualPartInfo);
        }
        return visualParts;
    }
}
