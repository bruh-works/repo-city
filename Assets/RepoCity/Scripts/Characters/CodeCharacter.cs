using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A character made of code: the Mesh2Motion human (CC0) drawn with the CodeSkin shader,
    /// plus a stream of glyph particles coming off the body. Drives the Animator from gameplay.
    /// </summary>
    public class CodeCharacter : MonoBehaviour
    {
        public enum Action { None = 0, OpenDoor = 1, Interact = 2, FixBug = 3, LandThreePoint = 4, Listen = 5 }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int GroundedId = Animator.StringToHash("Grounded");
        static readonly int JumpId = Animator.StringToHash("Jump");
        static readonly int ActionId = Animator.StringToHash("Action");
        static readonly int DoActionId = Animator.StringToHash("DoAction");

        public Animator Animator { get; private set; }
        public SkinnedMeshRenderer Body { get; private set; }
        ParticleSystem trail;
        float baseRate;

        /// <summary>Spawns the model as a child of <paramref name="parent"/> and dresses it in code.</summary>
        public static CodeCharacter Create(Transform parent, GameObject modelPrefab, RuntimeAnimatorController controller,
                                           Material skinTemplate, Material particleTemplate, Color color, float modelYaw = 0f)
        {
            var model = Instantiate(modelPrefab, parent);
            model.name = "Code Body";
            // Keep the importer's own root transform (it can carry an axis fix) and turn it to face forward.
            model.transform.localPosition = modelPrefab.transform.localPosition;
            model.transform.localRotation = Quaternion.Euler(0f, modelYaw, 0f) * modelPrefab.transform.localRotation;

            var character = parent.gameObject.AddComponent<CodeCharacter>();
            character.Body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            character.Animator = model.GetComponent<Animator>();
            if (character.Animator == null) character.Animator = model.AddComponent<Animator>();
            character.Animator.runtimeAnimatorController = controller;
            character.Animator.applyRootMotion = false;
            character.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (character.Body != null)
            {
                // Store each vertex's rest-pose position and normal (UV2, UV3) so the shader can lay digits out
                // evenly in real space; they stay glued to the skin as the body animates.
                if (character.Body.sharedMesh.isReadable)
                {
                    var mesh = Instantiate(character.Body.sharedMesh);
                    mesh.name = "Code Body Mesh";
                    mesh.SetUVs(2, new System.Collections.Generic.List<Vector3>(mesh.vertices));
                    mesh.SetUVs(3, new System.Collections.Generic.List<Vector3>(mesh.normals));
                    character.Body.sharedMesh = mesh;
                }
                else Debug.LogWarning("Repo City: the character mesh needs Read/Write enabled for the code skin.");

                var skin = new Material(skinTemplate) { name = "Code Skin (instance)" };
                skin.SetTexture("_GlyphTex", GlyphAtlas.Texture);
                skin.SetColor("_Color", color);
                character.Body.sharedMaterial = skin;
                character.Body.updateWhenOffscreen = true;
                character.Body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                character.trail = CreateTrail(model.transform, character.Body, particleTemplate, color);
                character.baseRate = 40f;
            }
            return character;
        }

        static ParticleSystem CreateTrail(Transform parent, SkinnedMeshRenderer body, Material template, Color color)
        {
            var go = new GameObject("Code Trail");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            // Particle vertex colors are 8-bit, so pass the hue at full strength and let the shader add the glow.
            var hue = color / Mathf.Max(color.maxColorComponent, 1f);
            hue.a = 1f;

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
            main.startColor = hue;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.03f;
            main.maxParticles = 800;

            var emission = ps.emission;
            emission.rateOverTime = 40f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
            shape.skinnedMeshRenderer = body;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 4;
            sheet.numTilesY = 4;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            sheet.cycleCount = 1;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(template) { name = "Code Trail (instance)" };
            mat.SetTexture("_GlyphTex", GlyphAtlas.Texture);
            renderer.sharedMaterial = mat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
            return ps;
        }

        /// <summary>His body and its digit trail shown or hidden (hidden: a first-person view, as at a kiosk's counter,
        /// where the trail would float up past the camera).</summary>
        public void SetShown(bool on)
        {
            if (Body != null) Body.enabled = on;
            if (trail == null) return;
            var r = trail.GetComponent<ParticleSystemRenderer>();
            if (r != null) r.enabled = on;
            if (!on) trail.Clear(true);
        }

        /// <summary>Horizontal speed in meters per second; also thickens the digit trail when running.</summary>
        public void SetMotion(float speed, bool grounded)
        {
            if (Animator == null) return;
            Animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
            Animator.SetBool(GroundedId, grounded);
            if (trail != null)
            {
                var emission = trail.emission;
                emission.rateOverTime = baseRate + speed * 45f;
            }
        }

        public void Jump()
        {
            if (Animator != null) Animator.SetTrigger(JumpId);
        }

        public void Play(Action action)
        {
            if (Animator == null) return;
            Animator.SetInteger(ActionId, (int)action);
            Animator.SetTrigger(DoActionId);
        }
    }
}
