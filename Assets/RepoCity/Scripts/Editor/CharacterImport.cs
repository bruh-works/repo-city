using System.IO;
using UnityEditor;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Import settings for the Mesh2Motion character (CC0): Generic rig, no imported materials
    /// (the code skin is applied at runtime), and looping for the locomotion and idle clips.
    /// </summary>
    class CharacterImport : AssetPostprocessor
    {
        const string Folder = "Assets/RepoCity/Characters/";
        static readonly string[] Looping = { "idle-a", "walk", "jog", "sprint", "jump-air", "idle-listening" };

        public override uint GetVersion() => 5;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            bool isAnimation = Path.GetFileName(assetPath).StartsWith("Anim_");
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.bakeAxisConversion = true; // Blender is Z-up; bake the fix into the data, not a root rotation
            // The animation files have a single top node ("Armature"); without this Unity drops it and the clip paths
            // (root/pelvis/...) stop matching the character's (Armature/root/pelvis/...), so the bones never move.
            importer.preserveHierarchy = true;
            // The code skin copies the body's rest pose into extra UV channels at runtime, which needs Read/Write.
            importer.isReadable = !isAnimation;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = isAnimation;
            importer.importBlendShapes = !isAnimation;
            importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath).Substring("Anim_".Length);
            bool loop = System.Array.IndexOf(Looping, name) >= 0;
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = name;
                clip.loopTime = loop;
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
            }
            importer.clipAnimations = clips;
        }
    }
}
