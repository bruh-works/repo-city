using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Repo City menu: sets up the night city scene, rebuilds it from city.json,
    /// and saves screenshots (an overview and a top-down map) to the Screenshots folder.
    /// Batch mode: Unity.exe -batchmode -projectPath repo-city -executeMethod RepoCity.EditorTools.RepoCityMenu.BatchPreview
    /// </summary>
    public static class RepoCityMenu
    {
        const string Root = "Assets/RepoCity";
        const string ScenePath = Root + "/Scenes/City.unity";
        const string CityJsonPath = Root + "/Data/city.json";
        const string WorldJsonPath = Root + "/Data/world.json";
        const string ProfilePath = Root + "/Settings/NightProfile.asset";
        const string CharacterModelPath = Root + "/Characters/RepoCityHuman.fbx";
        const string ControllerPath = Root + "/Characters/CodeHuman.controller";
        static readonly Color Night = new Color32(0x0d, 0x11, 0x17, 0xff);

        /// <summary>Locomotion blend (idle, walk, jog, sprint), jumps, and one-shot actions, rebuilt from the clips each time.</summary>
        static RuntimeAnimatorController EnsureAnimatorController()
        {
            AnimationClip Clip(string name)
            {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath($"{Root}/Characters/Animations/Anim_{name}.fbx"))
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
                Debug.LogError($"Repo City: animation clip '{name}' not found.");
                return null;
            }

            if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Action", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("DoAction", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;

            var loco = ctrl.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = UnityEditor.Animations.BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("idle-a"), 0f);
            tree.AddChild(Clip("walk"), 1.8f);
            tree.AddChild(Clip("jog"), 4.6f);
            tree.AddChild(Clip("sprint"), 8.5f);
            sm.defaultState = loco;

            var jumpStart = sm.AddState("JumpStart"); jumpStart.motion = Clip("jump-start");
            var jumpAir = sm.AddState("JumpAir"); jumpAir.motion = Clip("jump-air");
            var jumpLand = sm.AddState("JumpLand"); jumpLand.motion = Clip("jump-land");
            var toJump = sm.AddAnyStateTransition(jumpStart);
            toJump.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Jump");
            toJump.duration = 0.08f; toJump.canTransitionToSelf = false;
            var toAir = jumpStart.AddTransition(jumpAir); toAir.hasExitTime = true; toAir.exitTime = 0.7f; toAir.duration = 0.1f;
            var startLand = jumpStart.AddTransition(jumpLand);
            startLand.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Grounded");
            startLand.hasExitTime = true; startLand.exitTime = 0.5f; startLand.duration = 0.08f;
            var airLand = jumpAir.AddTransition(jumpLand);
            airLand.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Grounded");
            airLand.hasExitTime = false; airLand.duration = 0.06f;
            var landLoco = jumpLand.AddTransition(loco); landLoco.hasExitTime = true; landLoco.exitTime = 0.45f; landLoco.duration = 0.2f;

            string[] actions = { "open-door", "interact", "fixing-kneeling", "land-three-point", "idle-listening" };
            for (int i = 0; i < actions.Length; i++)
            {
                var state = sm.AddState(actions[i]);
                state.motion = Clip(actions[i]);
                var into = sm.AddAnyStateTransition(state);
                into.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "DoAction");
                into.AddCondition(UnityEditor.Animations.AnimatorConditionMode.Equals, i + 1, "Action");
                into.duration = 0.15f; into.canTransitionToSelf = false;
                var back = state.AddTransition(loco); back.hasExitTime = true; back.exitTime = 0.92f; back.duration = 0.25f;
            }
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        [MenuItem("Repo City/Set Up City Scene", priority = 0)]
        public static void SetUpCityScene()
        {
            EnsureLayer("Repo Man");
            EnsureFolder(Root, "Materials");
            EnsureFolder(Root, "Scenes");
            EnsureFolder(Root, "Settings");

            var facade = EnsureMaterial("Facade", "RepoCity/Facade");
            var road = EnsureMaterial("Road", "RepoCity/Road");
            var ground = EnsureMaterial("Ground", "RepoCity/Ground");
            var glow = EnsureMaterial("Glow", "RepoCity/Glow");
            var skin = EnsureMaterial("CodeSkin", "RepoCity/CodeSkin");
            var particles = EnsureMaterial("CodeParticles", "RepoCity/GlyphParticle");
            var text = EnsureMaterial("Text", "RepoCity/Text");
            var realFacade = EnsureMaterial("RealFacade", "RepoCity/RealFacade");
            if (facade == null || road == null || ground == null || glow == null || skin == null || particles == null || text == null) return;
            if (skin.GetVector("_Cells").x > 60f)
            {
                // Bigger glyph cells, so digits read at play distance; less fill, so the body reads as code.
                skin.SetVector("_Cells", new Vector4(36f, 54f, 0f, 0f));
                skin.SetFloat("_Fill", 0.03f);
                skin.SetFloat("_RimStrength", 0.5f);
                EditorUtility.SetDirty(skin);
            }

            var cityJson = AssetDatabase.LoadAssetAtPath<TextAsset>(CityJsonPath);
            if (cityJson == null)
            {
                Debug.LogError($"Repo City: {CityJsonPath} is missing. Run Tools/bake/bake.mjs first.");
                return;
            }

            var active = EditorSceneManager.GetActiveScene();
            bool alreadyOpen = active.path == ScenePath;
            if (!alreadyOpen && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = alreadyOpen ? active
                : File.Exists(ScenePath) ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Night lighting: no sun, no skybox, dark ambient, fog that matches the sky.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.03f, 0.04f, 0.05f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0016f;
            RenderSettings.fogColor = Night;

            var builder = Object.FindAnyObjectByType<CityBuilder>();
            if (builder == null) builder = new GameObject("Repo City").AddComponent<CityBuilder>();
            builder.cityJson = cityJson;
            builder.facadeMaterial = facade;
            builder.roadMaterial = road;
            builder.groundMaterial = ground;
            builder.doorMaterial = glow;
            builder.Build();

            // Play mode: Repo Man (player) and Contribution Man, made of code.
            var game = builder.GetComponent<RepoCityGame>();
            if (game == null) game = builder.gameObject.AddComponent<RepoCityGame>();
            game.city = builder;
            game.characterModel = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterModelPath);
            game.characterController = EnsureAnimatorController();
            game.codeSkin = skin;
            game.codeParticles = particles;
            game.glowMaterial = glow;
            game.groundMaterial = ground;
            game.textMaterial = text;
            game.modelYaw = 180f; // the model faces -Z; turn it so it runs forward
            game.worldData = AssetDatabase.LoadAssetAtPath<TextAsset>(WorldJsonPath);
            game.realFacadeMaterial = realFacade;
            game.compass = EnsureCompass();
            // The hoverboard camera's shake: a noise profile that ships in the Cinemachine package (Unity Companion License).
            game.boardShake = AssetDatabase.LoadAssetAtPath<Unity.Cinemachine.NoiseSettings>("Packages/com.unity.cinemachine/Presets/Noise/Handheld_wideangle_mild.asset");
            if (game.boardShake == null) Debug.LogWarning("Repo City: Cinemachine's Handheld_wideangle_mild noise profile is missing; the board camera won't shake.");
            if (game.worldData == null) Debug.LogWarning($"Repo City: no world outline at {WorldJsonPath}; run Tools/bake to make one.");
            EditorUtility.SetDirty(game);
            if (game.characterModel == null) Debug.LogError($"Repo City: character model missing at {CharacterModelPath}.");

            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.allowHDR = true;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 6000f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            if (cam.GetComponent<FlyCamera>() == null) cam.gameObject.AddComponent<FlyCamera>();
            EnsureGlitch(cam);
            EnsureHazards();
            EnsureSightCone();
            float r = builder.Layout != null ? builder.Layout.outerRadius : 800f;
            cam.transform.SetPositionAndRotation(new Vector3(0f, r * 0.2f, -r * 0.62f), Quaternion.Euler(16f, 0f, 0f));

            var profile = EnsureNightProfile();
            var volume = Object.FindAnyObjectByType<Volume>();
            if (volume == null) volume = new GameObject("Night Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            Debug.Log($"Repo City: scene ready at {ScenePath}. Press Play and fly with WASD + right mouse.");
        }

        // A user layer by this name, in the first free slot. The Overwriters' eyes (Scripts/Run/Overwriter.cs) look for
        // what's on "Repo Man": his body, and a trigger at his chest. Layers live in ProjectSettings/TagManager.asset.
        static int EnsureLayer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) { Debug.LogError("Repo City: can't open ProjectSettings/TagManager.asset."); return -1; }
            var tags = new SerializedObject(assets[0]);
            var layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = name;
                tags.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                Debug.Log($"Repo City: added the layer \"{name}\" (layer {i}).");
                return i;
            }
            Debug.LogError($"Repo City: no free layer for \"{name}\".");
            return -1;
        }

        const string CompassRoot = Root + "/ThirdParty/HorizontalCompass";

        // The compass strip at the top of the screen: CommanderFoo/Unity-Horizontal-Compass (MIT, vendored unchanged in
        // ThirdParty/HorizontalCompass) on a PanelRenderer, with RepoCompass on top for the waypoints and the look.
        static RepoCompass EnsureCompass()
        {
            var go = GameObject.Find("Compass");
            if (go == null) go = new GameObject("Compass");
            var panel = go.GetComponent<UnityEngine.UIElements.PanelRenderer>();
            if (panel == null) panel = go.AddComponent<UnityEngine.UIElements.PanelRenderer>();
            // Our own copy of the compass's panel settings, scaling with the screen like the rest of the HUD
            // (1920 x 1080 reference) where the original keeps a constant physical size.
            const string panelPath = Root + "/UI/RepoCityCompassPanel.asset";
            var settings = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(panelPath);
            if (settings == null)
            {
                var original = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(CompassRoot + "/UI/Compass Panel Settings.asset");
                if (original != null)
                {
                    settings = Object.Instantiate(original);
                    AssetDatabase.CreateAsset(settings, panelPath);
                }
            }
            if (settings != null)
            {
                settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1920, 1080);
                settings.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
                settings.match = 0.5f;
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
            panel.panelSettings = settings;
            panel.visualTreeAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(CompassRoot + "/UI/Compass.uxml");
            var controller = go.GetComponent<net.pixeldepth.horizontal_compass.Compass_Controller>();
            if (controller == null) controller = go.AddComponent<net.pixeldepth.horizontal_compass.Compass_Controller>();
            var anchor = go.transform.Find("Compass Anchor");
            if (anchor == null)
            {
                anchor = new GameObject("Compass Anchor").transform;
                anchor.SetParent(go.transform, false);
            }
            var so = new SerializedObject(controller);
            so.FindProperty("panelRenderer").objectReferenceValue = panel;
            so.FindProperty("playerTransform").objectReferenceValue = anchor; // RepoCompass hangs it on Repo Man
            so.FindProperty("compassFOV").floatValue = 130f;
            so.FindProperty("distanceUnit").enumValueIndex = (int)net.pixeldepth.horizontal_compass.Distance_Unit.KILOMETERS;
            so.ApplyModifiedPropertiesWithoutUndo();
            var compass = go.GetComponent<RepoCompass>();
            if (compass == null) compass = go.AddComponent<RepoCompass>();
            compass.controller = controller;
            compass.panel = panel;
            compass.anchor = anchor;
            compass.style = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(Root + "/UI/RepoCityCompass.uss");
            EditorUtility.SetDirty(compass);
            if (panel.panelSettings == null || panel.visualTreeAsset == null || compass.style == null)
                Debug.LogError($"Repo City: the compass's UI files are missing ({CompassRoot}/UI, {Root}/UI/RepoCityCompass.uss).");
            return compass;
        }

        // Screen corruption: KinoGlitch URP (keijiro/KinoGlitchURP, Unlicense). Its analog and digital passes go on both URP
        // renderers, and their controllers on the main camera at zero strength, which is off. The run will drive them.
        // Resources/GlitchFallbackProfile holds URP's own effects for the fallback; as an asset it also keeps URP from
        // stripping those post-processing variants out of builds.
        static void EnsureGlitch(Camera cam)
        {
            foreach (var path in new[] { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" })
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) { Debug.LogWarning($"Repo City: no URP renderer at {path}"); continue; }
                EnsureRendererFeature(data, "KinoGlitch.AnalogGlitchRendererFeature", "KinoGlitch Analog");
                EnsureRendererFeature(data, "KinoGlitch.DigitalGlitchRendererFeature", "KinoGlitch Digital");
            }
            EnsureFocusBlur();
            const string shaders = "Packages/jp.keijiro.kino-glitch.universal/Runtime/";
            var analog = cam.GetComponent<KinoGlitch.AnalogGlitchController>();
            if (analog == null) analog = cam.gameObject.AddComponent<KinoGlitch.AnalogGlitchController>();
            SetShader(analog, shaders + "AnalogGlitch.shader");
            var digital = cam.GetComponent<KinoGlitch.DigitalGlitchController>();
            if (digital == null) digital = cam.gameObject.AddComponent<KinoGlitch.DigitalGlitchController>();
            SetShader(digital, shaders + "DigitalGlitch.shader");

            EnsureFolder(Root, "Resources");
            const string fallbackPath = Root + "/Resources/GlitchFallbackProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(fallbackPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, fallbackPath);
            }
            Get<ChromaticAberration>(profile).intensity.Override(1f);
            var grain = Get<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Medium4);
            grain.intensity.Override(1f);
            grain.response.Override(0.5f);
            var vignette = Get<Vignette>(profile);
            vignette.intensity.Override(0.5f);
            vignette.smoothness.Override(0.6f);
            vignette.color.Override(new Color(0.55f, 0f, 0.06f));
            Get<LensDistortion>(profile).intensity.Override(-0.35f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        const string SightConePath = Root + "/Resources/SightCone.mat";

        // An Overwriter's sight on the street (Shaders/SightCone.shader, our own): a faint red fan fading out toward the end
        // of its 28 m, with rings sweeping out. In Resources, so web builds keep the shader.
        static void EnsureSightCone()
        {
            EnsureFolder(Root, "Resources");
            var shader = Shader.Find("RepoCity/SightCone");
            if (shader == null) { Debug.LogError("Repo City: the RepoCity/SightCone shader is missing (Shaders/SightCone.shader)."); return; }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SightConePath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "SightCone" };
                AssetDatabase.CreateAsset(mat, SightConePath);
            }
            mat.shader = shader;
            mat.SetFloat("_Range", 28f); // Overwriter.SightRange
            // Faint: on a night street in linear color, a little added red already reads strongly. The rings carry it.
            mat.SetFloat("_Strength", 0.06f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }

        const string ShieldRoot = Root + "/ThirdParty/StylisedShield";
        const string HazardShieldPath = Root + "/Resources/HazardShield.mat", IntegrityProfilePath = Root + "/Resources/IntegrityProfile.asset";

        // Corruption hazards (Scripts/Run/Corruption.cs). Resources/HazardShield is the energy shield Shader Graph from
        // daniel-ilett/shaders-stylised-shield (MIT, vendored in ThirdParty/StylisedShield) in red: scan lines, a band
        // running up it, the edge glow and the glow where it cuts into the street and the buildings; the hexagons and the
        // collision ripples are off. Its keywords are shader features, so a build keeps only the ones this material uses.
        // Resources/IntegrityProfile is the look as Integrity falls: URP's own red vignette, desaturation, color fringes
        // and grain (the run director fades it in).
        static void EnsureHazards()
        {
            EnsureFolder(Root, "Resources");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShieldRoot + "/EnergyShield.shadergraph");
            if (shader == null) Debug.LogError($"Repo City: the shield Shader Graph is missing at {ShieldRoot}/EnergyShield.shadergraph.");
            else
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(HazardShieldPath);
                if (mat == null)
                {
                    mat = new Material(shader) { name = "HazardShield" };
                    AssetDatabase.CreateAsset(mat, HazardShieldPath);
                }
                mat.shader = shader;
                // The graph's alpha is the base color's, one value over the whole dome: a light red tint. Everything
                // bright is emission: the scan lines, a band sweeping down, and the ring where the dome meets the street.
                mat.SetColor("_BaseColor", new Color(0.9f, 0.05f, 0.04f, 0.22f));
                mat.SetColor("_EmissionColor", new Color(8f, 0.35f, 0.25f));
                // With the hexagons off, the graph still adds this flat glow (times the missing hexagon texture, white).
                mat.SetVector("_GlowStrengthMinMax", new Vector4(0f, 0.04f, 0f, 0f));
                mat.SetTexture("_ScanlineTexture", EnsureScanlines());
                mat.SetVector("_ScrollVelocity", new Vector4(0f, 0.015f, 0f, 0f));
                mat.SetFloat("_ScanlineStrength", 0.35f);
                mat.SetFloat("_IntersectionStrength", 2f);
                mat.SetFloat("_IntersectionThickness", 0.8f);
                mat.SetFloat("_BigScanlineStrength", 0.6f);
                mat.SetFloat("_BigScanlineThickness", 0.03f);
                mat.SetFloat("_BigScanlineSpeed", 0.5f);
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_Smoothness", 0.2f);
                // The edge glow traces the UV seams, made for a flat shield: on a sphere it's one bright meridian.
                foreach (var (keyword, on) in new[] { ("USE_SCANLINES", true), ("USE_BIG_SCANLINE", true), ("USE_EDGE_GLOW", false),
                                                      ("USE_INTERSECTION", true), ("USE_HEXAGON_GLOW", false), ("USE_COLLISION_RIPPLES", false) })
                {
                    // The toggle's float and the keyword itself, so the inspector and the build agree.
                    if (mat.HasProperty(keyword)) mat.SetFloat(keyword, on ? 1f : 0f);
                    if (mat.HasProperty("_" + keyword)) mat.SetFloat("_" + keyword, on ? 1f : 0f);
                    mat.SetKeyword(new LocalKeyword(shader, keyword), on);
                }
                EditorUtility.SetDirty(mat);
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(IntegrityProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, IntegrityProfilePath);
            }
            var vignette = Get<Vignette>(profile);
            vignette.intensity.Override(0.55f);
            vignette.smoothness.Override(0.7f);
            vignette.color.Override(new Color(0.6f, 0.02f, 0.05f));
            var adjust = Get<ColorAdjustments>(profile);
            adjust.saturation.Override(-55f);
            adjust.contrast.Override(12f);
            Get<ChromaticAberration>(profile).intensity.Override(0.7f);
            var grain = Get<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Medium4);
            grain.intensity.Override(0.6f);
            grain.response.Override(0.6f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        // Our own scan lines for the dome: 128 thin lines from pole to pole (the graph samples the sphere's own UVs, and
        // its 8-stripe texture spreads over a 9 m dome as four wide bands).
        static Texture2D EnsureScanlines()
        {
            const string path = Root + "/Materials/HazardScanlines.asset";
            const int lines = 128, height = lines * 4;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null && tex.height == height) return tex;
            if (tex != null) AssetDatabase.DeleteAsset(path);
            tex = new Texture2D(4, height, TextureFormat.RGBA32, true, false) { name = "HazardScanlines", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[4 * height];
            byte[] profile = { 255, 90, 0, 0 };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < 4; x++)
                {
                    byte v = profile[y % 4];
                    pixels[y * 4 + x] = new Color32(v, v, v, 255);
                }
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }

        /// <summary>
        /// Screenshots/hazard-*.png: a corruption dome on the plaza seen from the street, from inside, and while it warns;
        /// and figure-integrity-*.png: Repo Man decompiling as Integrity falls, with the Integrity look at that strength.
        /// </summary>
        [MenuItem("Repo City/Save Hazard Shots", priority = 24)]
        public static void SaveHazardShots()
        {
            var game = Object.FindAnyObjectByType<RepoCityGame>();
            var shield = AssetDatabase.LoadAssetAtPath<Material>(HazardShieldPath);
            var look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(IntegrityProfilePath);
            if (game == null || game.characterModel == null || shield == null || look == null) { Debug.LogError("Repo City: run Set Up City Scene first."); return; }
            string dir = ScreenshotDir();
            bool fog = RenderSettings.fog, async = ShaderUtil.allowAsyncCompilation;
            RenderSettings.fog = false;
            ShaderUtil.allowAsyncCompilation = false; // or a shader variant still compiling is left out of the first shot
            var cam = TempCamera();
            cam.nearClipPlane = 0.1f;
            cam.fieldOfView = 60f;

            // The dome, 18 m ahead of where a new game starts, as big as a stage-two dome.
            var spawn = game.PlazaSpawn;
            var center = new Vector3(spawn.x, 0f, spawn.z + 18f);
            if (Physics.Raycast(center + Vector3.up * 300f, Vector3.down, out var hit, 400f)) center.y = hit.point.y;
            const float radius = 9f;
            var dome = Run.CorruptionField.BuildDome(center, radius, shield, out var instance);
            var ring = Run.CorruptionField.BuildRing(center, radius, game.glowMaterial);
            void Shoot(string file, Vector3 from, Vector3 at)
            {
                cam.transform.position = from;
                cam.transform.LookAt(at);
                Capture(cam, Path.Combine(dir, file), 1280, 720);
            }
            Shoot("hazard-dome.png", center + new Vector3(4f, 2.2f, -22f), center + Vector3.up * 3f);
            Shoot("hazard-inside.png", center + new Vector3(2f, 1.7f, -3f), center + new Vector3(-1f, 2.5f, 8f));
            Run.CorruptionField.SetStrength(instance, shield, 0.35f);
            dome.transform.localScale = Vector3.one * radius * 2f * 0.6f;
            Shoot("hazard-warning.png", center + new Vector3(4f, 2.2f, -22f), center + Vector3.up * 3f);
            Object.DestroyImmediate(dome);
            Object.DestroyImmediate(ring);
            Object.DestroyImmediate(instance);

            // Repo Man at 100, 60, 30 and 5 Integrity.
            var holder = new GameObject("Figure (temporary)");
            CodeCharacter.Create(holder.transform, game.characterModel, game.characterController, game.codeSkin, game.codeParticles, game.repoManColor, game.modelYaw);
            var body = holder.transform.Find("Code Body").gameObject;
            var skin = holder.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
            var trail = holder.GetComponentInChildren<ParticleSystem>();
            var clip = FindClip("idle-a");
            if (clip != null) clip.SampleAnimation(body, clip.length * 0.3f);
            if (trail != null) trail.Simulate(1.2f, true, true);
            var volume = new GameObject("Integrity volume (temporary)").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = look;
            cam.fieldOfView = 35f;
            var mid = body.transform.position + Vector3.up * 0.9f;
            foreach (int integrity in new[] { 100, 60, 30, 5 })
            {
                float k = integrity / 100f;
                skin.SetFloat("_Integrity", k);
                volume.weight = (1f - k) * 0.85f;
                VolumeManager.instance.Update(cam.transform, ~0);
                Shoot($"figure-integrity-{integrity}.png", mid + new Vector3(0f, 0.2f, 4.2f), mid);
            }
            Object.DestroyImmediate(volume.gameObject);
            Object.DestroyImmediate(skin);
            Object.DestroyImmediate(holder);
            RenderSettings.fog = fog;
            ShaderUtil.allowAsyncCompilation = async;
            Object.DestroyImmediate(cam.gameObject);
            Debug.Log($"Repo City: hazard and Integrity shots saved to {dir}");
        }

        static void SetShader(Component component, string path)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) { Debug.LogError($"Repo City: no shader at {path}"); return; }
            var so = new SerializedObject(component);
            so.FindProperty("_shader").objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The close-up's focus blur (FocusBlur): its pass on both URP renderers. Its controller goes on the
        /// camera when a close-up first needs it, and its shader is in Resources.</summary>
        public static void EnsureFocusBlur()
        {
            foreach (var path in new[] { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" })
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) { Debug.LogWarning($"Repo City: no URP renderer at {path}"); continue; }
                EnsureRendererFeature(data, typeof(FocusBlurRendererFeature), "Repo City Focus Blur");
            }
        }

        // The renderer feature classes are internal to KinoGlitch, so they're found by name. A feature lives inside the
        // renderer asset, listed in m_RendererFeatures with its local file id in m_RendererFeatureMap.
        static void EnsureRendererFeature(UniversalRendererData data, string typeName, string label)
        {
            var type = System.Type.GetType($"{typeName}, KinoGlitch.Runtime");
            if (type == null) { Debug.LogError($"Repo City: {typeName} isn't loaded; is jp.keijiro.kino-glitch.universal installed?"); return; }
            EnsureRendererFeature(data, type, label);
        }

        static void EnsureRendererFeature(UniversalRendererData data, System.Type type, string label)
        {
            if (data.rendererFeatures.Exists(f => f != null && f.GetType() == type)) return;
            var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
            feature.name = label;
            AssetDatabase.AddObjectToAsset(feature, data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
            var so = new SerializedObject(data);
            var features = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"Repo City: added {label} to {AssetDatabase.GetAssetPath(data)}");
        }

        /// <summary>
        /// Screenshots/glitch-editor-{none,analog,digital,fallback}.png: the main camera with each effect at the web test's
        /// strengths, to compare with the web build (index.html?glitch).
        /// </summary>
        [MenuItem("Repo City/Save Glitch Shots", priority = 23)]
        public static void SaveGlitchShots()
        {
            var cam = Camera.main;
            var analog = cam != null ? cam.GetComponent<KinoGlitch.AnalogGlitchController>() : null;
            var digital = cam != null ? cam.GetComponent<KinoGlitch.DigitalGlitchController>() : null;
            var fallback = Resources.Load<VolumeProfile>("GlitchFallbackProfile");
            if (analog == null || digital == null || fallback == null) { Debug.LogError("Repo City: the glitch isn't set up; run Set Up City Scene."); return; }
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(dir);
            Capture(cam, Path.Combine(dir, "glitch-editor-none.png"), 1280, 720);
            PerfProbe.SetTestAnalog(analog, true);
            Capture(cam, Path.Combine(dir, "glitch-editor-analog.png"), 1280, 720);
            PerfProbe.SetTestAnalog(analog, false);
            digital.Intensity = PerfProbe.TestDigital;
            Capture(cam, Path.Combine(dir, "glitch-editor-digital.png"), 1280, 720);
            digital.Intensity = 0f;
            var go = new GameObject("Glitch test volume (temporary)");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.sharedProfile = fallback;
            VolumeManager.instance.Update(cam.transform, ~0);
            Capture(cam, Path.Combine(dir, "glitch-editor-fallback.png"), 1280, 720);
            Object.DestroyImmediate(go);
            Debug.Log($"Repo City: glitch shots saved to {dir}");
        }

        [MenuItem("Repo City/Rebuild City", priority = 1)]
        public static void RebuildCity()
        {
            var builder = Object.FindAnyObjectByType<CityBuilder>();
            if (builder == null) { Debug.LogError("Repo City: no CityBuilder in the open scene. Use Set Up City Scene."); return; }
            builder.Build();
        }

        [MenuItem("Repo City/Save Screenshots", priority = 20)]
        public static void SaveScreenshots()
        {
            var builder = Object.FindAnyObjectByType<CityBuilder>();
            if (builder == null || builder.Layout == null) { Debug.LogError("Repo City: build the city first."); return; }

            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(dir);

            var cam = Camera.main;
            if (cam != null) Capture(cam, Path.Combine(dir, "overview.png"), 1920, 1080);

            var go = new GameObject("Screenshot Camera (temporary)");
            var shot = go.AddComponent<Camera>();
            shot.clearFlags = CameraClearFlags.SolidColor;
            shot.backgroundColor = Night;
            shot.allowHDR = true;
            shot.nearClipPlane = 0.5f;
            shot.farClipPlane = 6000f;
            shot.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            // Street level: stand on a ring road in the middle of the city, looking along a district.
            var layout = builder.Layout;
            if (layout.lots.Count > 0)
            {
                var lot = layout.lots[layout.lots.Count / 2];
                var outward = lot.position.normalized;
                var eye = lot.position - outward * 70f + Vector3.up * 14f;
                var target = lot.position + Vector3.up * (lot.height * 0.4f);
                shot.fieldOfView = 70f;
                shot.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                Capture(shot, Path.Combine(dir, "street.png"), 1920, 1080);
            }

            // Top-down map, without fog.
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            shot.orthographic = true;
            shot.orthographicSize = layout.outerRadius * 1.05f;
            shot.transform.SetPositionAndRotation(new Vector3(0f, 1500f, 0f), Quaternion.Euler(90f, 0f, 0f));
            Capture(shot, Path.Combine(dir, "map.png"), 2048, 2048);
            RenderSettings.fog = fog;
            Object.DestroyImmediate(go);

            Debug.Log($"Repo City: screenshots saved to {dir}");
        }

        /// <summary>
        /// An aerial map of Repo City, north up, for finding the repos that have a real city to shift into: each one's
        /// distance, clock direction and compass bearing from where Repo Man starts a new game (facing 12 o'clock),
        /// range rings every 250 m, a bearing for every clock hour, and a compass rose. Screenshots/aerial-map.png.
        /// </summary>
        [MenuItem("Repo City/Save Aerial Map", priority = 22)]
        public static void SaveAerialMap()
        {
            var builder = Object.FindAnyObjectByType<CityBuilder>();
            var game = Object.FindAnyObjectByType<RepoCityGame>();
            if (builder == null || builder.Layout == null || builder.Doors == null || game == null) { Debug.LogError("Repo City: set up the city scene first."); return; }
            string indexPath = Path.Combine(Application.streamingAssetsPath, "RealCities", "index.json");
            var index = File.Exists(indexPath) ? JsonUtility.FromJson<RealCityIndex>(File.ReadAllText(indexPath)) : null;

            const float Y = 400f;                          // above every roof
            float half = builder.Layout.outerRadius + 150f; // half the map's width, in meters
            var start = new Vector3(0f, 0f, -builder.settings.plazaRadius * 0.45f);
            InteriorBuilder.TextMaterial = game.textMaterial;
            var root = new GameObject("Aerial map overlay (temporary)");
            var kit = new MeshKit();
            var plateColor = new Color(0.006f, 0.02f, 0.012f);
            var lineColor = new Color(0.1f, 0.42f, 0.2f);
            var textColor = new Color(0.62f, 1f, 0.7f);

            Vector3 At(Vector3 p, float lift = 0f) => new Vector3(p.x, Y + lift, p.z);
            Vector3 Toward(float bearing) => new Vector3(Mathf.Sin(bearing * Mathf.Deg2Rad), 0f, Mathf.Cos(bearing * Mathf.Deg2Rad));
            void Line(Vector3 a, Vector3 b, float width, Color c, float lift = 0f)
            {
                var d = b - a; d.y = 0f;
                if (d.sqrMagnitude < 1e-4f) return;
                var side = Vector3.Cross(Vector3.up, d.normalized) * (width * 0.5f);
                kit.Quad(At(a - side, lift), At(b - side, lift), At(b + side, lift), At(a + side, lift), Vector3.up, c);
            }
            void Ring(Vector3 center, float radius, float width, Color c, float lift = 0f)
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(radius * 0.4f), 24, 220);
                for (int i = 0; i < n; i++) Line(center + Toward(i * 360f / n) * radius, center + Toward((i + 1) * 360f / n) * radius, width, c, lift);
            }
            void Disc(Vector3 center, float radius, Color c, float lift = 0f)
            {
                for (int i = 0; i < 32; i++)
                    kit.Quad(At(center, lift), At(center + Toward(i * 11.25f) * radius, lift), At(center + Toward((i + 1) * 11.25f) * radius, lift),
                             At(center + Toward((i + 1) * 11.25f) * radius, lift), Vector3.up, c);
            }
            void Rect(float xMin, float zMin, float xMax, float zMax, Color c, float lift = 0f) =>
                kit.Quad(At(new Vector3(xMin, 0f, zMin), lift), At(new Vector3(xMax, 0f, zMin), lift), At(new Vector3(xMax, 0f, zMax), lift),
                         At(new Vector3(xMin, 0f, zMax), lift), Vector3.up, c);
            void Text(string text, Vector3 p, float height, Color c, TextAnchor anchor)
            {
                var tm = InteriorBuilder.Label(root.transform, text, At(p, 3f), Quaternion.Euler(90f, 0f, 0f), height, c, anchor);
                tm.alignment = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.LowerLeft ? TextAlignment.Left
                             : anchor == TextAnchor.UpperRight || anchor == TextAnchor.MiddleRight || anchor == TextAnchor.LowerRight ? TextAlignment.Right
                             : TextAlignment.Center;
            }

            // Range rings around the start, and a spoke for every clock hour with its compass bearing.
            for (int r = 250; r <= 1000; r += 250)
            {
                Ring(start, r, 2.4f, lineColor);
                Text($"{r:N0} m", start + Toward(15f) * (r + 14f), 17f, textColor * 0.8f, TextAnchor.LowerLeft);
            }
            for (int h = 0; h < 12; h++)
            {
                var dir = Toward(h * 30f);
                Line(start + dir * 40f, start + dir * (builder.Layout.outerRadius + 30f), 1.6f, lineColor * 0.8f);
                Text($"{(h == 0 ? 12 : h)} o'clock\n{h * 30:000}°", start + dir * (builder.Layout.outerRadius + 78f), 19f, textColor, TextAnchor.MiddleCenter);
            }

            // Where Repo Man starts.
            Ring(start, 15f, 3.5f, new Color(0.85f, 1.3f, 0.9f), 1f);
            Disc(start, 6f, new Color(0.85f, 1.3f, 0.9f), 1f);
            Text("START", start + new Vector3(0f, 0f, -26f), 18f, textColor, TextAnchor.UpperCenter);

            // The repos with a real city, labeled by distance, clock direction and bearing; labels kept apart.
            var placed = new List<UnityEngine.Rect>();
            var found = new List<(Vector3 door, RepoInfo repo, Color color, string city)>();
            // One real city's repos (Palo Alto's, the first baked): with every city they'd crowd the map.
            if (index?.cities != null && index.cities.Length > 0)
                foreach (var c in new[] { System.Array.Find(index.cities, x => x.slug == "palo-alto") ?? index.cities[0] })
                    foreach (var id in c.repoIds)
                    {
                        int ri = System.Array.FindIndex(builder.City.repos, r => r.id == id);
                        int di = ri < 0 ? -1 : builder.Doors.FindIndex(d => d.repoIndex == ri);
                        if (di >= 0) found.Add((builder.Doors[di].position, builder.City.repos[ri], game.DistrictColor(builder.City.repos[ri]), c.name));
                    }
            found.Sort((a, b) => b.door.z.CompareTo(a.door.z));
            const float LabelHeight = 21f;
            foreach (var (door, repo, color, cityName) in found)
            {
                var to = door - start; to.y = 0f;
                float bearing = Mathf.Repeat(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 360f);
                int clock = Mathf.RoundToInt(bearing / 30f) % 12;
                string text = $"{repo.id}\n{to.magnitude:N0} m · {(clock == 0 ? 12 : clock)} o'clock · {Mathf.RoundToInt(bearing) % 360:000}°";
                float width = Mathf.Max(repo.id.Length, 26) * LabelHeight * 0.55f + 16f, height = LabelHeight * 2.5f + 10f;
                bool east = door.x >= start.x;
                float x0 = east ? door.x + 22f : door.x - 22f - width;
                float z = door.z;
                var rect = new UnityEngine.Rect(x0, z - height * 0.5f, width, height);
                for (int step = 1; step < 80 && placed.Exists(p => p.Overlaps(rect)); step++)
                    rect.y = z - height * 0.5f + (step % 2 == 1 ? -1f : 1f) * ((step + 1) / 2) * 7f;
                placed.Add(rect);
                Rect(rect.xMin, rect.yMin, rect.xMax, rect.yMax, plateColor, 1f);
                Rect(east ? rect.xMin : rect.xMax - 3f, rect.yMin, east ? rect.xMin + 3f : rect.xMax, rect.yMax, color * 1.2f, 2f);
                var edge = new Vector3(east ? rect.xMin : rect.xMax, 0f, rect.center.y);
                Line(door, edge, 1.8f, color, 0.5f);
                Text(text, new Vector3(east ? rect.xMin + 10f : rect.xMax - 10f, 0f, rect.center.y), LabelHeight,
                     Color.Lerp(color, Color.white, 0.55f), east ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                Ring(door, 13f, 3f, Color.white * 1.2f, 1.5f);
                Disc(door, 8.5f, color * 1.5f, 2f);
            }

            // A compass rose in the top-left corner, the title and legend in the bottom-left.
            var rose = new Vector3(-half + 170f, 0f, half - 170f);
            Ring(rose, 95f, 2.4f, textColor * 0.9f);
            for (int d = 0; d < 360; d += 15)
                Line(rose + Toward(d) * (d % 90 == 0 ? 72f : d % 45 == 0 ? 80f : 86f), rose + Toward(d) * 95f, d % 45 == 0 ? 2.6f : 1.4f, textColor * 0.9f);
            kit.Quad(At(rose + Toward(0f) * 70f, 1f), At(rose + Toward(90f) * 13f, 1f), At(rose + Toward(180f) * 10f, 1f), At(rose + Toward(270f) * 13f, 1f),
                     Vector3.up, new Color(0.7f, 1.4f, 0.8f));
            Text("N", rose + Toward(0f) * 122f, 34f, Color.white, TextAnchor.MiddleCenter);
            Text("E", rose + Toward(90f) * 120f, 24f, textColor, TextAnchor.MiddleCenter);
            Text("S", rose + Toward(180f) * 120f, 24f, textColor, TextAnchor.MiddleCenter);
            Text("W", rose + Toward(270f) * 120f, 24f, textColor, TextAnchor.MiddleCenter);
            var cityNames = new List<string>();
            foreach (var f in found) if (!cityNames.Contains(f.city)) cityNames.Add(f.city);
            Text("REPO CITY  ·  AERIAL MAP", new Vector3(-half + 40f, 0f, -half + 100f), 40f, Color.white, TextAnchor.LowerLeft);
            Text($"North is up. Distance, clock direction and compass bearing from where Repo Man starts (facing 12 o'clock).\n" +
                 $"Rings every 250 m. Ringed dots: the {found.Count} repos whose lobby table shifts you into a real city" +
                 $"{(cityNames.Count > 0 ? $" ({string.Join(", ", cityNames)})" : "")}.",
                 new Vector3(-half + 40f, 0f, -half + 86f), 19f, textColor, TextAnchor.UpperLeft);

            kit.Spawn("Overlay", root.transform, game.glowMaterial);

            var go = new GameObject("Aerial Map Camera (temporary)");
            var shot = go.AddComponent<Camera>();
            shot.clearFlags = CameraClearFlags.SolidColor;
            shot.backgroundColor = Night;
            shot.allowHDR = true;
            shot.orthographic = true;
            shot.orthographicSize = half;
            shot.nearClipPlane = 0.5f;
            shot.farClipPlane = 3000f;
            shot.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            shot.transform.SetPositionAndRotation(new Vector3(0f, 1500f, 0f), Quaternion.Euler(90f, 0f, 0f));
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            Shader.SetGlobalFloat("_RepoMapMode", 1f); // roofs in their district colors, as on the in-game map
            string path = Path.Combine(ScreenshotDir(), "aerial-map.png");
            Capture(shot, path, 2400, 2400);
            Shader.SetGlobalFloat("_RepoMapMode", 0f);
            RenderSettings.fog = fog;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(root);
            Debug.Log($"Repo City: aerial map with {found.Count} real-city repos saved to {path}");
        }

        [MenuItem("Repo City/Save Character Screenshots", priority = 21)]
        public static void SaveFigureShots()
        {
            var game = Object.FindAnyObjectByType<RepoCityGame>();
            if (game == null || game.characterModel == null) { Debug.LogError("Repo City: set up the city scene first."); return; }
            string dir = ScreenshotDir();

            var holder = new GameObject("Figure (temporary)");
            var character = CodeCharacter.Create(holder.transform, game.characterModel, game.characterController, game.codeSkin, game.codeParticles, game.repoManColor, game.modelYaw);
            var body = holder.transform.Find("Code Body").gameObject;
            var trail = holder.GetComponentInChildren<ParticleSystem>();
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            var cam = TempCamera();
            cam.fieldOfView = 35f;

            void Shoot(string clipName, float at, string file, Vector3 from)
            {
                var clip = FindClip(clipName);
                if (clip != null) clip.SampleAnimation(body, clip.length * at);
                if (trail != null) trail.Simulate(1.2f, true, true);
                // Aim at the middle of the body. (The skinned bounds lag a render behind, and for some clips
                // they don't match what's drawn at all, so they make a poor target.)
                var center = body.transform.position + Vector3.up * 0.9f;
                cam.transform.position = center + from;
                cam.transform.LookAt(center);
                Capture(cam, Path.Combine(dir, file), 1280, 1280);
            }

            Shoot("idle-a", 0.3f, "figure-idle.png", new Vector3(0f, 0.2f, 4.2f));
            Shoot("idle-a", 0.3f, "figure-idle-back.png", new Vector3(0f, 0.2f, -4.2f));
            Shoot("land-three-point", 0.18f, "figure.png", new Vector3(2.2f, 0.4f, 3.6f));
            Shoot("idle-a", 0.3f, "figure-close.png", new Vector3(0f, 0.55f, 1.6f));
            // From his right side mid-sprint: running forward (+Z) means running toward the right of the picture.
            Shoot("sprint", 0.25f, "figure-run.png", new Vector3(4.6f, 0.2f, 0f));

            // On the hoverboard.
            var board = Hoverboard.Create(holder, body.transform, game.glowMaterial, game.codeParticles, game.repoManColor);
            board.SetRiding(true);
            Shoot("idle-a", 0.3f, "figure-board.png", new Vector3(2.8f, 0.9f, 3.6f));

            RenderSettings.fog = fog;
            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(holder);
            Debug.Log($"Repo City: character screenshots saved to {dir}");
        }

        /// <summary>Logs where the character's bones end up, in the bind pose and after sampling a clip.</summary>
        public static void DebugFigure()
        {
            var game = Object.FindAnyObjectByType<RepoCityGame>();
            if (game == null || game.characterModel == null) { Debug.LogError("Repo City: set up the city scene first."); return; }
            var prefab = game.characterModel.transform;
            var lines = new System.Text.StringBuilder("Repo City figure debug\n");
            lines.AppendLine($"prefab root rot {prefab.localEulerAngles} scale {prefab.localScale}");
            foreach (Transform child in prefab)
                lines.AppendLine($"  child '{child.name}' rot {child.localEulerAngles} scale {child.localScale} pos {child.localPosition}");
            var smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null)
                lines.AppendLine($"  mesh bounds {smr.sharedMesh.bounds.size} center {smr.sharedMesh.bounds.center}; smr on '{smr.name}' rot {smr.transform.localEulerAngles}; rootBone {(smr.rootBone ? smr.rootBone.name : "none")}");

            var holder = new GameObject("Figure debug (temporary)");
            var body = Object.Instantiate(game.characterModel, holder.transform);
            void Report(string label)
            {
                Transform Find(string n) { foreach (var t in body.GetComponentsInChildren<Transform>()) if (t.name == n) return t; return null; }
                var head = Find("head"); var pelvis = Find("pelvis"); var footL = Find("foot_l");
                lines.AppendLine($"{label}: head {(head ? head.position.ToString("F2") : "-")} pelvis {(pelvis ? pelvis.position.ToString("F2") : "-")} foot_l {(footL ? footL.position.ToString("F2") : "-")}");
            }
            Report("bind pose");
            var clip = FindClip("idle-a");
            if (clip != null)
            {
                clip.SampleAnimation(body, clip.length * 0.3f);
                Report("idle-a sampled");
                var bindings = AnimationUtility.GetCurveBindings(clip);
                int shown = 0;
                foreach (var b in bindings)
                {
                    if (b.path.Split('/').Length > 3) continue;
                    lines.AppendLine($"  curve path '{b.path}' {b.propertyName}");
                    if (++shown > 12) break;
                }
            }
            Object.DestroyImmediate(holder);
            Debug.Log(lines.ToString());
        }

        [MenuItem("Repo City/Save Interior Screenshots", priority = 22)]
        public static void SaveInteriorShots()
        {
            var game = Object.FindAnyObjectByType<RepoCityGame>();
            var builder = Object.FindAnyObjectByType<CityBuilder>();
            if (game == null || builder == null || builder.City == null) { Debug.LogError("Repo City: set up the city scene first."); return; }
            string dir = ScreenshotDir();

            // Show a repo with several folders, so the floors have something on them.
            var repos = builder.City.repos;
            int best = System.Array.FindIndex(repos, r => r.id == "torvalds/linux");
            if (best < 0)
            {
                best = 0;
                for (int i = 0; i < repos.Length; i++)
                {
                    int folders = repos[i].tree == null ? 0 : System.Array.FindAll(repos[i].tree, t => t.EndsWith("/")).Length;
                    if (folders >= 3 && (repos[best].tree == null || repos[i].stars > repos[best].stars)) best = i;
                }
            }
            int lot = builder.Layout.lots.FindIndex(l => l.repoIndex == best);
            var color = lot >= 0 ? builder.Layout.wedges[builder.Layout.lots[lot].wedge].color : Color.green;
            var floor = new Material(game.groundMaterial);
            floor.SetFloat("_PlazaRadius", 0f);
            floor.SetFloat("_GridSize", 2f);
            InteriorBuilder.TextMaterial = game.textMaterial;
            WorldMap.Load(game.worldData);
            var interior = InteriorBuilder.Build(repos[best], color, game.glowMaterial, floor,
                builder.Bugs != null ? builder.Bugs.OpenBugs(best) : new System.Collections.Generic.List<string>());

            var cam = TempCamera();
            cam.fieldOfView = 70f;
            var o = InteriorBuilder.Origin;
            cam.transform.SetPositionAndRotation(o + new Vector3(0f, 2.2f, -8.5f), Quaternion.Euler(-8f, 0f, 0f));
            Capture(cam, Path.Combine(dir, "interior.png"), 1920, 1080);
            cam.transform.SetPositionAndRotation(o + new Vector3(5f, 2.4f, 0f), Quaternion.Euler(0f, -90f, 0f));
            Capture(cam, Path.Combine(dir, "interior-wall.png"), 1920, 1080);
            // The origin table, as you see it walking in.
            var table = o + InteriorBuilder.OriginTableAt;
            cam.transform.position = table + new Vector3(-1.4f, 2.3f, -3.5f);
            cam.transform.LookAt(table + new Vector3(0f, 1.45f, 0.3f));
            Capture(cam, Path.Combine(dir, "interior-origin.png"), 1920, 1080);
            if (interior.floors.Count > 1)
            {
                // Floor 1: up the corridor from the elevator, then back at the elevator.
                var f1 = interior.floors[1].arrival;
                cam.transform.SetPositionAndRotation(f1 + new Vector3(0f, 1.75f, -1.2f), Quaternion.identity);
                Capture(cam, Path.Combine(dir, "interior-floor.png"), 1920, 1080);
                cam.transform.SetPositionAndRotation(f1 + new Vector3(0f, 1.75f, 4.5f), Quaternion.Euler(0f, 180f, 0f));
                Capture(cam, Path.Combine(dir, "interior-elevator.png"), 1920, 1080);
            }
            Debug.Log($"Repo City: {repos[best].id} has {interior.floors.Count - 1} floors above the lobby");
            Object.DestroyImmediate(interior.root);

            // A repo placed by its top contributors: the cyan pin and the contributors' dots.
            int crew = System.Array.FindIndex(repos, r => r.id == "vuejs/vue" && r.geoFrom == "contributors");
            if (crew < 0) crew = System.Array.FindIndex(repos, r => r.geoFrom == "contributors" && r.spread != null && r.spread.Length >= 8);
            if (crew >= 0)
            {
                int crewLot = builder.Layout.lots.FindIndex(l => l.repoIndex == crew);
                var crewColor = crewLot >= 0 ? builder.Layout.wedges[builder.Layout.lots[crewLot].wedge].color : Color.green;
                var crewInterior = InteriorBuilder.Build(repos[crew], crewColor, game.glowMaterial, floor, System.Array.Empty<string>());
                var crewTable = o + InteriorBuilder.OriginTableAt;
                cam.transform.position = crewTable + new Vector3(-1.4f, 2.3f, -3.5f);
                cam.transform.LookAt(crewTable + new Vector3(0f, 1.45f, 0.3f));
                Capture(cam, Path.Combine(dir, "interior-origin-crew.png"), 1920, 1080);
                Debug.Log($"Repo City: {repos[crew].id} comes from {repos[crew].place} (top contributors)");
                Object.DestroyImmediate(crewInterior.root);
            }

            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(floor);
            Debug.Log($"Repo City: interior screenshots for {repos[best].id} saved to {dir}");
        }

        static Camera TempCamera()
        {
            var go = new GameObject("Screenshot Camera (temporary)");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.allowHDR = true;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 6000f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            return cam;
        }

        internal static string ScreenshotDir()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        static AnimationClip FindClip(string name)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath($"{Root}/Characters/Animations/Anim_{name}.fbx"))
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }

        /// <summary>For batch mode: set up the scene, save screenshots, quit.</summary>
        public static void BatchPreview()
        {
            SetUpCityScene();
            SaveScreenshots();
            EditorApplication.Exit(0);
        }

        internal static void Capture(Camera cam, string path, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request))
                RenderPipeline.SubmitRenderRequest(cam, request);
            else
            {
                var old = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = old;
            }

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        static Material EnsureMaterial(string name, string shaderName)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"Repo City: shader {shaderName} not found. Check the Console for shader errors.");
                return null;
            }
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static VolumeProfile EnsureNightProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            var bloom = Get<Bloom>(profile);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(1.4f);
            bloom.scatter.Override(0.7f);

            var tone = Get<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);

            var vignette = Get<Vignette>(profile);
            vignette.intensity.Override(0.25f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        // Volume components must be stored as sub-assets of the profile, or they're lost on reload.
        static T Get<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var existing)) return existing;
            var component = profile.Add<T>(true);
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
        }
    }
}
