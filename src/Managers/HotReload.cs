using System.Diagnostics;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PolyMod.Managers;

/// <summary>
/// Reloads the visual files of the loaded mods while the game runs, so that mod authors can test changes to their visuals without a restart.
/// </summary>
/// <remarks>
/// The visual files are the <c>.png</c> textures, the sprite info files (<c>sprites.json</c>, <c>sprites_*.json</c>)
/// and the prefab files (<c>prefabs.json</c>, <c>unitPrefab.json</c>, <c>improvementPrefab.json</c>, <c>resourcePrefab.json</c> and their <c>_*</c> variants).
/// From the GLD patches, a hot reload reads only the <c>preview</c> field of the tribes.
/// It does not read any other file again. Other changes to GLD patches, and changes to localization, audio, asset bundles and assemblies, need a restart.
/// It also only reloads the mods that PolyMod loaded at the start. It does not add new mods or remove mods.
/// </remarks>
public static class HotReload
{
    /// <summary>
    /// Happens after each successful <see cref="ReloadVisuals"/>.
    /// A mod that makes visuals in its own code can use it to make them again.
    /// </summary>
    public static event Action? OnVisualsReloaded;

    /// <summary>
    /// Reads the visual files of the loaded mods from disk again, and makes the sprites and the prefabs again.
    /// </summary>
    /// <remarks>
    /// The method does these steps:
    /// <list type="number">
    /// <item><description>It removes the mod textures, sprite infos, sprites, prefab descriptions and tribe preview tiles, and the mod sprites in the <c>Heads</c> cache of the sprite atlas manager.</description></item>
    /// <item><description>For each mod with the status <see cref="Mod.Status.Success"/>, it reads the files from <see cref="Mod.path"/>. First it loads the sprite info files and the tribe previews from the GLD patches of all mods, then the textures and the prefab files, in the load order of the mods.</description></item>
    /// <item><description>It makes the sprites with <see cref="Visual.CreateSprites"/> and <see cref="Visual.CreateInnerOriginSprites"/>, and the prefabs with <see cref="Prefabs.RecreatePrefabs"/>.</description></item>
    /// <item><description>It applies the tribe previews again with <see cref="TribePreviews.ApplyCustomPreviews"/>, and clears the cached preview images of the tribe selection screen, so that they show the new sprites.</description></item>
    /// <item><description>If a game map is shown, it clears the map and renders it again, so the game makes all tiles, units, improvements and resources again with the new sprites and prefabs.</description></item>
    /// <item><description>It destroys the old textures and sprites that PolyMod made. It does not destroy game sprites.</description></item>
    /// </list>
    /// The method does not change <see cref="Mod.files"/>, so the mod checksums stay the same.
    /// It does nothing before the game data is loaded.
    /// Call it from the main thread. If it is called while the game plays an action, the animations of that action can look wrong.
    /// </remarks>
    /// <returns>True if the visuals were reloaded, false if the game data is not loaded yet.</returns>
    public static bool ReloadVisuals()
    {
        if (!Main.fullyInitialized)
        {
            Plugin.logger.LogWarning("Hot reload is not possible before the game data is loaded");
            return false;
        }

        Plugin.logger.LogInfo("Hot reloading visuals...");
        Stopwatch stopwatch = Stopwatch.StartNew();

        Dictionary<string, Texture2D> oldTextures = new(Registry.textures);
        Dictionary<string, Sprite> oldSprites = new(Registry.sprites);
        Dictionary<string, Visual.SpriteInfo> oldSpriteInfos = new(Registry.spriteInfos);

        ClearVisualRegistries(oldSprites.Keys);
        LoadVisualFiles();

        Visual.CreateSprites();
        Visual.CreateInnerOriginSprites();
        Prefabs.RecreatePrefabs();
        TribePreviews.ApplyCustomPreviews();
        TribePreviews.ClearPreviewImageCache();

        RerenderMap();
        DestroyOldAssets(oldTextures, oldSprites, oldSpriteInfos);

        stopwatch.Stop();
        Plugin.logger.LogInfo($"Hot reloaded visuals in {stopwatch.ElapsedMilliseconds}ms");

        try
        {
            OnVisualsReloaded?.Invoke();
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Error in a hot reload listener: {exception}");
        }
        return true;
    }

    /// <summary>
    /// Removes the mod textures, sprite infos, sprites, prefab descriptions and tribe preview tiles.
    /// It also removes each old mod sprite from the <c>Heads</c> cache of the sprite atlas manager, so that a sprite that a mod no longer has does not stay in the game.
    /// </summary>
    /// <param name="oldSpriteNames">The names of the mod sprites before the reload.</param>
    private static void ClearVisualRegistries(IEnumerable<string> oldSpriteNames)
    {
        var cachedSprites = GameManager.GetSpriteAtlasManager().cachedSprites;
        if (cachedSprites.ContainsKey("Heads"))
        {
            var headsCache = cachedSprites["Heads"];
            foreach (string spriteName in oldSpriteNames)
                headsCache.Remove(spriteName);
        }

        Registry.textures.Clear();
        Registry.spriteInfos.Clear();
        Registry.sprites.Clear();
        Registry.tribePreviews.Clear();
        Visual.pendingInnerOriginSpriteInfos.Clear();

        Prefabs.unitInfos.Clear();
        Prefabs.improvementInfos.Clear();
        Prefabs.resourceInfos.Clear();
    }

    /// <summary>
    /// Reads the files of each loaded mod from disk and loads the visual files.
    /// The sprite info files and the tribe previews of all mods load first, as at the start of the game. Then the textures and the prefab files load.
    /// For the tribe previews, the method reads only the <c>preview</c> field of the tribes in each GLD patch, with <see cref="TribePreviews.LoadPreviewsFromPatch"/>.
    /// If PolyMod cannot read a mod, the method writes an error to the log and skips that mod.
    /// </summary>
    private static void LoadVisualFiles()
    {
        List<(Mod mod, List<Mod.File> files)> modFiles = new();
        foreach (Mod mod in Registry.mods.Values)
        {
            if (mod.status != Mod.Status.Success || mod.path == null)
                continue;

            try
            {
                modFiles.Add((mod, Loader.ReadModContainer(mod.path, out _)));
            }
            catch (Exception exception)
            {
                Plugin.logger.LogError($"Hot reload could not read the {mod.id} mod from {mod.path}: {exception.Message}");
            }
        }

        foreach (var (mod, files) in modFiles)
        {
            foreach (Mod.File file in files)
            {
                string fileName = Path.GetFileName(file.name);
                if (Regex.IsMatch(fileName, @"^sprites(?:_(.*))?\.json$"))
                {
                    Loader.LoadSpriteInfoFile(mod, file);
                }
                else if (Regex.IsMatch(fileName, @"^patch(_.*)?\.json$"))
                {
                    try
                    {
                        string patchText = new StreamReader(new MemoryStream(file.bytes)).ReadToEnd();
                        TribePreviews.LoadPreviewsFromPatch(mod, JObject.Parse(patchText));
                    }
                    catch (Exception exception)
                    {
                        Plugin.logger.LogError($"Hot reload could not read the patch {file.name} from {mod.id} mod: {exception.Message}");
                    }
                }
            }
        }

        foreach (var (mod, files) in modFiles)
        {
            foreach (Mod.File file in files)
            {
                if (Path.GetExtension(file.name) == ".png")
                    Loader.LoadTextureFile(mod, file);
                else
                    Loader.ProcessPrefabFiles(mod, file);
            }
        }
    }

    /// <summary>
    /// Clears the shown game map and renders it again, if a game map is shown.
    /// The game then makes all tiles, units, improvements and resources again from the current prefabs and sprites.
    /// If an error occurs, the method writes it to the log.
    /// </summary>
    private static void RerenderMap()
    {
        try
        {
            MapRenderer mapRenderer = MapRenderer.Current;
            MapData? map = GameManager.GameState?.Map;
            if (mapRenderer == null || map == null)
                return;

            mapRenderer.Clear();
            mapRenderer.RenderMap(map);
        }
        catch (Exception exception)
        {
            Plugin.logger.LogError($"Hot reload could not render the map again: {exception}");
        }
    }

    /// <summary>
    /// Destroys the textures and sprites that PolyMod made before the reload.
    /// </summary>
    /// <remarks>
    /// The method destroys each old texture from a <c>.png</c> file, and each old sprite.
    /// It also destroys the texture of an old sprite if PolyMod made that texture, which is the case for a sprite with an outline and for an <see cref="Visual.OriginType.Inner"/> sprite with a changed pivot or pixels per unit.
    /// It does not destroy an <see cref="Visual.OriginType.Inner"/> sprite without changes, because that sprite is a game sprite.
    /// </remarks>
    /// <param name="oldTextures">The mod textures before the reload.</param>
    /// <param name="oldSprites">The mod sprites before the reload.</param>
    /// <param name="oldSpriteInfos">The sprite infos before the reload.</param>
    private static void DestroyOldAssets(
        Dictionary<string, Texture2D> oldTextures,
        Dictionary<string, Sprite> oldSprites,
        Dictionary<string, Visual.SpriteInfo> oldSpriteInfos)
    {
        foreach (var (spriteName, sprite) in oldSprites)
        {
            if (sprite == null)
                continue;

            oldSpriteInfos.TryGetValue(spriteName, out Visual.SpriteInfo? spriteInfo);
            bool isInner = spriteInfo?.spriteOrigin?.originType == Visual.OriginType.Inner;
            bool hasChanges = spriteInfo != null
                && (spriteInfo.outline != null || spriteInfo.pivot != null || spriteInfo.pixelsPerUnit != null);

            if (isInner && !hasChanges)
                continue;

            if (spriteInfo?.outline != null || isInner)
                UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }

        foreach (Texture2D texture in oldTextures.Values)
        {
            if (texture != null)
                UnityEngine.Object.Destroy(texture);
        }
    }
}
