using HarmonyLib;
using Newtonsoft.Json.Linq;
using Polytopia.Data;
using UnityEngine;
using Il2CppSystem.Linq;
using PolyMod.Json;
using System.Text.Json.Serialization;
using PolytopiaBackendBase.Common;

namespace PolyMod.Managers;

/// <summary>
/// The manager for the world previews that the tribe selection screen shows.
/// It changes the preview maps of tribes with the preview tiles from mods.
/// </summary>
public static class TribePreviews
{
    /// <summary>
    /// The changes to one tile of a tribe preview map. A mod gives these changes in the <c>preview</c> field of a tribe.
    /// </summary>
    public class PreviewTile
    {
        /// <summary>The x coordinate of the tile. If it is null, PolyMod does not change a tile.</summary>
        [JsonInclude]
        public int? x = null;
        /// <summary>The y coordinate of the tile. If it is null, PolyMod does not change a tile.</summary>
        [JsonInclude]
        public int? y = null;
        /// <summary>The new terrain type of the tile. If it is <c>None</c>, PolyMod keeps the terrain.</summary>
        [JsonInclude]
        [JsonConverter(typeof(EnumCacheJson<Polytopia.Data.TerrainData.Type>))]
        public Polytopia.Data.TerrainData.Type terrainType = Polytopia.Data.TerrainData.Type.None;
        /// <summary>
        /// The new resource type on the tile. If it is null, PolyMod keeps the resource.
        /// If it is <c>None</c>, PolyMod removes the resource.
        /// </summary>
        [JsonInclude]
        [JsonConverter(typeof(EnumCacheJson<ResourceData.Type>))]
        public ResourceData.Type? resourceType = null;
        /// <summary>
        /// The new unit type on the tile. If it is null, PolyMod keeps the unit.
        /// If it is <c>None</c>, PolyMod removes the unit.
        /// </summary>
        [JsonInclude]
        [JsonConverter(typeof(EnumCacheJson<UnitData.Type>))]
        public UnitData.Type? unitType = null;
        /// <summary>
        /// The new improvement type on the tile. If it is null, PolyMod keeps the improvement.
        /// If it is <c>None</c>, PolyMod removes the improvement.
        /// </summary>
        [JsonInclude]
        [JsonConverter(typeof(EnumCacheJson<ImprovementData.Type>))]
        public ImprovementData.Type? improvementType = null;
        /// <summary>
        /// The new effect types on the tile. If the list is empty, PolyMod keeps the effects.
        /// If not, the list replaces all effects of the tile.
        /// </summary>
        [JsonInclude]
        [JsonConverter(typeof(EnumCacheListJson<TileData.EffectType>))]
        public List<TileData.EffectType> tileEffects = new();
    }

    /// <summary>
    /// The data that PolyMod uses to make the preview of one tribe.
    /// </summary>
    /// <param name="arrayIdx">
    /// The index of the preview in <c>TribePreviewRegistry.saveStateDatas</c>.
    /// For a tribe without a game preview, it is the index of the fallback preview.
    /// </param>
    /// <param name="saveStateData">The game preview that PolyMod changes.</param>
    /// <param name="customPreview">The tile changes from the mod.</param>
    public record PreviewInfo(int arrayIdx, SaveStateData saveStateData, PreviewTile[] customPreview);

    /// <summary>
    /// The previews of the game, before PolyMod first changed them. It is null until <see cref="ApplyCustomPreviews"/> runs for the first time.
    /// </summary>
    private static List<SaveStateData>? vanillaSaveStateDatas;

    /// <summary>
    /// The changed previews that <see cref="ApplyCustomPreviews"/> made. The next call destroys them.
    /// </summary>
    private static readonly List<SaveStateData> customSaveStateDatas = new();

    /// <summary>
    /// A Harmony postfix on <c>TribePreviewRegistry.PreloadTribePreviews</c>.
    /// It calls <see cref="ApplyCustomPreviews"/>.
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(TribePreviewRegistry), nameof(TribePreviewRegistry.PreloadTribePreviews))]
    public static void PreloadTribePreviews()
    {
        ApplyCustomPreviews();
    }

    /// <summary>
    /// Applies the preview tiles in <see cref="Registry.tribePreviews"/> to the preview of each tribe.
    /// </summary>
    /// <remarks>
    /// The first time, the method keeps a copy of the previews of the game. Each call starts again from that copy, so a second call does not apply the tiles twice.
    /// The preview of a tribe has the name <c>worldpreview_</c> and the tribe name.
    /// If the game has a preview with that name, the method replaces it with the changed copy.
    /// If not, the method changes a copy of the fallback preview and adds it to the list of previews.
    /// The method destroys the changed previews of the previous call.
    /// If the game has not loaded its previews yet, the method does nothing.
    /// </remarks>
    internal static void ApplyCustomPreviews()
    {
        if (TribePreviewRegistry.saveStateDatas == null)
            return;

        vanillaSaveStateDatas ??= TribePreviewRegistry.saveStateDatas.ToList();
        List<SaveStateData> saveStateDatas = new(vanillaSaveStateDatas);

        foreach (SaveStateData oldCustomSaveStateData in customSaveStateDatas)
        {
            if (oldCustomSaveStateData != null)
                UnityEngine.Object.Destroy(oldCustomSaveStateData);
        }
        customSaveStateDatas.Clear();

        Dictionary<string, PreviewInfo> previewSaveStateDatas = new();

        SaveStateData fallbackSaveStateData = saveStateDatas[TribePreviewRegistry.fallbackStateIndex];
        foreach (string tribe in Registry.tribePreviews.Keys)
        {
            string previewId = "worldpreview_" + tribe;
            PreviewTile[] customPreview = Registry.tribePreviews[tribe];
            previewSaveStateDatas[previewId] = new(TribePreviewRegistry.fallbackStateIndex, fallbackSaveStateData, customPreview);
        }

        for (int i = 0; i < saveStateDatas.Count; i++)
        {
            SaveStateData saveStateData = saveStateDatas[i];
            if (previewSaveStateDatas.TryGetValue(saveStateData.name, out PreviewInfo? existingPreview))
            {
                previewSaveStateDatas[saveStateData.name] = new(i, saveStateData, existingPreview.customPreview);
            }
        }

        foreach (string previewId in previewSaveStateDatas.Keys)
        {
            var data = previewSaveStateDatas[previewId];
            SaveStateData? customSaveStateData = ApplyCustomPreview(previewId, data.saveStateData, data.customPreview);
            if (customSaveStateData == null)
                continue;

            customSaveStateDatas.Add(customSaveStateData);
            if (data.arrayIdx == TribePreviewRegistry.fallbackStateIndex)
                saveStateDatas.Add(customSaveStateData);
            else
                saveStateDatas[data.arrayIdx] = customSaveStateData;
        }

        TribePreviewRegistry.saveStateDatas = saveStateDatas.ToArray();
    }

    /// <summary>
    /// Destroys the cached preview images of the tribe selection screen and clears the cache.
    /// The game then takes a new snapshot of each preview the next time it shows it.
    /// Both caches can hold the same image, so the method destroys each image only once.
    /// </summary>
    internal static void ClearPreviewImageCache()
    {
        List<Texture2D> textures = new(previewImageCache.Values);
        foreach (var entry in TribePreviewRegistry.tribePreviewCache)
            textures.Add(entry.Value);

        List<int> destroyed = new();
        foreach (Texture2D texture in textures)
        {
            if (texture == null || destroyed.Contains(texture.GetInstanceID()))
                continue;
            destroyed.Add(texture.GetInstanceID());
            UnityEngine.Object.Destroy(texture);
        }
        TribePreviewRegistry.tribePreviewCache.Clear();
        previewImageCache.Clear();
    }

    /// <summary>
    /// The preview images of the tribe selection screen, keyed by the mix tribe, the tribe and the skin.
    /// </summary>
    /// <remarks>
    /// The game caches each image in <c>TribePreviewRegistry.tribePreviewCache</c> with an int key such as <c>tribe * 100 + skin</c>.
    /// The exact formula changes between game versions, but in each of them the key is unique only for ids below 100.
    /// The ids of custom skins and tribes start at <see cref="Plugin.AUTOIDX_STARTS_FROM"/>, so two previews can get the same key.
    /// For example, the first custom skin of Kickoo (8 * 100 + 1000) has the key of the default Cymanti preview (18 * 100 + 0),
    /// and the preview that the user opens first is then shown for both.
    /// This cache has a key without collisions. <see cref="SelectTribePopup_SetBackground_Prefix"/> and <see cref="SelectTribePopup_SetBackground_CachePostfix"/>
    /// use it in place of the cache of the game, so they do not depend on the formula of the game.
    /// </remarks>
    private static readonly Dictionary<(TribeType mixTribe, TribeType tribe, SkinType skin), Texture2D> previewImageCache = new();

    /// <summary>
    /// Gets the key of a preview in <see cref="previewImageCache"/>.
    /// </summary>
    /// <param name="popup">The tribe selection popup.</param>
    /// <returns>The mix tribe, or <c>None</c> if there is no mix tribe, the tribe and the skin of the popup.</returns>
    private static (TribeType mixTribe, TribeType tribe, SkinType skin) GetPreviewKey(SelectTribePopup popup)
    {
        TribeType mixTribe = popup.mixTribeData != null ? popup.mixTribeData.type : TribeType.None;
        return (mixTribe, popup.tribeData.type, popup.SkinType);
    }

    /// <summary>
    /// A Harmony prefix on <c>SelectTribePopup.SetBackground</c>. It fixes the key collisions of the preview image cache of the game.
    /// </summary>
    /// <remarks>
    /// If <see cref="previewImageCache"/> has the image of this preview, the patch shows it, as the cached branch of the original method does, and skips the original method.
    /// If not, the patch empties the cache of the game, which can have an image of another preview under the same key, and lets the original method make a new image.
    /// The images stay in <see cref="previewImageCache"/>, so emptying the cache of the game does not lose them. See <see cref="previewImageCache"/>.
    /// </remarks>
    /// <param name="__instance">The tribe selection popup.</param>
    /// <returns>False if the patch showed a cached image. True to let the original method make the image.</returns>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(SelectTribePopup), nameof(SelectTribePopup.SetBackground))]
    private static bool SelectTribePopup_SetBackground_Prefix(SelectTribePopup __instance)
    {
        if (__instance.tribeData == null)
            return true;

        if (previewImageCache.TryGetValue(GetPreviewKey(__instance), out Texture2D? texture) && texture != null)
        {
            __instance.worldPreviewRawImage.texture = texture;
            __instance.worldPreviewRawImage.color = Color.white;
            return false;
        }

        TribePreviewRegistry.tribePreviewCache.Clear();
        return true;
    }

    /// <summary>
    /// A Harmony postfix on <c>SelectTribePopup.SetBackground</c>. It keeps the image that the original method made in <see cref="previewImageCache"/>.
    /// The prefix emptied the cache of the game before the original method ran, so the only image in that cache is the new one.
    /// </summary>
    /// <param name="__instance">The tribe selection popup.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(SelectTribePopup), nameof(SelectTribePopup.SetBackground))]
    private static void SelectTribePopup_SetBackground_CachePostfix(SelectTribePopup __instance)
    {
        if (__instance.tribeData == null)
            return;

        var key = GetPreviewKey(__instance);
        if (previewImageCache.TryGetValue(key, out Texture2D? cached) && cached != null)
            return;

        foreach (var entry in TribePreviewRegistry.tribePreviewCache)
        {
            if (entry.Value != null)
            {
                previewImageCache[key] = entry.Value;
                return;
            }
        }
    }

    /// <summary>
    /// Reads the <c>preview</c> field of each tribe in a GLD patch into <see cref="Registry.tribePreviews"/>.
    /// The key is the tribe name, as the <c>tribeData</c> object of the patch gives it.
    /// A preview from a later patch replaces a preview from an earlier patch, as when PolyMod merges the patches.
    /// If a preview is not valid, the method writes an error to the log and skips it.
    /// </summary>
    /// <param name="mod">The mod that contains the patch. The method uses it only in the error message.</param>
    /// <param name="patch">The GLD patch.</param>
    internal static void LoadPreviewsFromPatch(Mod mod, JObject patch)
    {
        JToken? tribeDataToken = patch["tribeData"];
        if (tribeDataToken == null || tribeDataToken.Type != JTokenType.Object)
            return;

        foreach (var tribe in tribeDataToken.Cast<JObject>().Properties().ToArray())
        {
            if (tribe == null || tribe.Value == null || tribe.Value.Type != JTokenType.Object)
                continue;

            try
            {
                ReadPreview(tribe.Name, tribe.Value.Cast<JObject>());
            }
            catch (Exception exception)
            {
                Plugin.logger.LogError($"Error on loading the preview of {tribe.Name} from {mod.id} mod: {exception.Message}");
            }
        }
    }

    /// <summary>
    /// Reads the <c>preview</c> field of one tribe entry into <see cref="Registry.tribePreviews"/>.
    /// If the entry has no <c>preview</c> array, the method does nothing.
    /// Both the GLD loading and the hot reload use this method, so they read previews the same way.
    /// </summary>
    /// <param name="tribeName">The name of the tribe, as the key of its entry in <c>tribeData</c>.</param>
    /// <param name="tribe">The tribe entry.</param>
    /// <exception cref="System.Text.Json.JsonException">The preview is not a valid array of preview tiles.</exception>
    internal static void ReadPreview(string tribeName, JObject tribe)
    {
        JToken? previewToken = tribe["preview"];
        if (previewToken == null || previewToken.Type != JTokenType.Array)
            return;

        Registry.tribePreviews[tribeName] = System.Text.Json.JsonSerializer.Deserialize<PreviewTile[]>(previewToken.ToString())!;
    }

    /// <summary>
    /// Makes a changed copy of a preview with the given tile changes.
    /// The method reads the game state from the compressed bytes of the preview and changes the tiles.
    /// It skips a tile change without coordinates or with coordinates that are not on the map.
    /// A new unit belongs to the current player and can move and attack.
    /// A new improvement starts at level 0, and the current player is its founder.
    /// </summary>
    /// <param name="previewId">The name of the new preview.</param>
    /// <param name="originalPreview">The preview to copy. The method does not change it.</param>
    /// <param name="preview">The tile changes to apply.</param>
    /// <returns>The new preview, or null if the method cannot read the bytes of the original preview.</returns>
    private static SaveStateData? ApplyCustomPreview(string previewId, SaveStateData originalPreview, PreviewTile[] preview)
    {
        SaveStateData? saveStateData = null;
        if (DiskSerializationHelpers.FromLZ4CompressedByteArray<ClientSerializationWrapper>(
            originalPreview.byteArray, out ClientSerializationWrapper clientSerializationWrapper, out int version))
        {
            GameState currentGameState = clientSerializationWrapper.GetCurrentGameState();
            foreach (var previewTile in preview)
            {
                if (previewTile.x == null || previewTile.y == null)
                    continue;

                WorldCoordinates coordinates = new((int)previewTile.x, (int)previewTile.y);
                TileData? tileData = currentGameState.Map.GetTile(coordinates);
                if (tileData == null)
                    continue;

                if (previewTile.terrainType != Polytopia.Data.TerrainData.Type.None)
                    tileData.terrain = previewTile.terrainType;

                if (previewTile.resourceType != null)
                {
                    ResourceState? resourceState = null;
                    ResourceData.Type resourceType = (ResourceData.Type)previewTile.resourceType;
                    if (resourceType != ResourceData.Type.None)
                    {
                        resourceState = new ResourceState { type = resourceType };
                    }
                    tileData.resource = resourceState;
                }

                if (previewTile.unitType != null)
                {
                    tileData.unit = null;
                    if (previewTile.unitType != Polytopia.Data.UnitData.Type.None &&
                        currentGameState.TryGetPlayer(currentGameState.CurrentPlayer, out PlayerState playerState) &&
                        currentGameState.GameLogicData.TryGetData((UnitData.Type)previewTile.unitType, out UnitData unitData))
                    {
                        UnitState unitState = ActionUtils.TrainUnit(currentGameState, playerState, tileData, unitData);
                        unitState.moved = false;
                        unitState.attacked = false;
                    }
                }


                if (previewTile.improvementType != null)
                {
                    tileData.improvement = null;
                    ImprovementData.Type improvementType = (ImprovementData.Type)previewTile.improvementType;
                    if (
                        previewTile.improvementType != ImprovementData.Type.None &&
                        currentGameState.GameLogicData.TryGetData(
                            improvementType,
                            out ImprovementData improvementData)
                        )
                    {
                        tileData.improvement = new ImprovementState
                        {
                            type = improvementData.type,
                            borderSize = (ushort)improvementData.borderSize,
                            level = 0,
                            xp = 0,
                            production = 1,
                            founded = (ushort)currentGameState.CurrentTurn,
                            baseScore = (ushort)improvementData.GetScoreReward(),
                            founder = currentGameState.CurrentPlayer
                        };
                    }
                }

                if (previewTile.tileEffects.Count > 0)
                    tileData.effects = new();

                foreach (TileData.EffectType tileEffect in previewTile.tileEffects)
                {
                    tileData.AddEffect(tileEffect);
                }
            }

            saveStateData = ScriptableObject.CreateInstance<SaveStateData>();
            saveStateData.name = previewId;
            saveStateData.byteArray = DiskSerializationHelpers.ToLZ4CompressedByteArray(clientSerializationWrapper, version);
        }

        return saveStateData;
    }

    /// <summary>
    /// A Harmony postfix on <c>SelectTribePopup.SetBackground</c>.
    /// If the <c>showCoordinates</c> setting is on, it replaces the world preview image with a new snapshot.
    /// The snapshot uses two times the camera size, so it shows a larger area of the preview map.
    /// If the snapshot fails, the patch writes a warning to the log.
    /// </summary>
    /// <param name="__instance">The tribe selection popup.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(SelectTribePopup), nameof(SelectTribePopup.SetBackground))]
    private static void SelectTribePopup_SetBackground(SelectTribePopup __instance)
    {
        if (!Plugin.config.showCoordinates)
            return;

        try
        {
            TribeType tribeType = (__instance.mixTribeData != null) ? __instance.mixTribeData.type : __instance.tribeData.type;

            __instance.mapSnapshot = new SpriteCamera.SnapshotMapData();
            __instance.mapSnapshot.LoadMapState(
                TribePreviewRegistry.GetTribePreviewData(tribeType, __instance.SkinType)
            );

            float width = __instance.worldPreviewRawImage.rectTransform.GetWidth();
            float height = __instance.worldPreviewRawImage.rectTransform.GetHeight();

            int tribeColor = PolytopiaDataManager.GetGameLogicData(
                VersionManager.GameLogicDataVersion
            ).GetTribeColor(
                tribeType,
                __instance.SkinType
            );

            var instance = SpriteCamera.instance;
            float baseOrthographicCameraSize = instance.spriteCamera.orthographicSize;

            instance.spriteCamera.orthographicSize = (float)baseOrthographicCameraSize * 2;

            Texture2D texture2D = SpriteCamera.TakeSnapshotOfMapState(
                __instance.mapSnapshot,
                width,
                height,
                tribeType,
                __instance.SkinType,
                tribeType,
                tribeColor
            );

            instance.spriteCamera.orthographicSize = baseOrthographicCameraSize;

            __instance.worldPreviewRawImage.texture = texture2D;
            __instance.worldPreviewRawImage.color = Color.white;
        }
        catch (Exception ex)
        {
            Plugin.logger.LogWarning($"Failed to load debug tribe preview {ex.Message}");
        }
    }

    /// <summary>
    /// Applies all Harmony patches in the <see cref="TribePreviews"/> class.
    /// </summary>
    internal static void Init()
    {
        Harmony.CreateAndPatchAll(typeof(TribePreviews));
    }
}
