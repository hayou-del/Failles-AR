using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace FaillesAR
{
    public sealed class RiftGame : MonoBehaviour
    {
        private enum Phase { Setup, Hunt, Seal, Closing, Won, Lost }

        private sealed class Creature
        {
            public Transform Body;
            public int Health;
            public int Index;
            public float EmergesAt;
            public Transform Crown;
        }

        private readonly List<ARRaycastHit> hits = new();
        private readonly List<Creature> creatures = new();
        private readonly List<Material> materials = new();
        private Phase phase;
        private Camera viewCamera;
        private ARRaycastManager raycasts;
        private ARSession session;
        private GameObject arena;
        private Transform rift;
        private Transform fracture;
        private Transform shockwave;
        private float shockAt = -10f;
        private readonly List<Mesh> generatedMeshes = new();
        private float closureTime;
        private int defeated;
        private int sealHits;
        private int wave, score, streak, best;
        private int charge;
        private const int ChargeNeeded = 6;
        private Mesh crystalMesh;
        private const int WaveCount = 3;
        private const int CreatureCount = 9;
        private Transform handRig, leftGlove, rightGlove;
        private readonly Transform[] leftEquipment = new Transform[2];
        private readonly Transform[] rightEquipment = new Transform[2];
        private int equipment;
        private bool IsIon => equipment == 0;
        private string EquipmentName => IsIon ? "Ion" : "Braise";
        private Light riftLight, pulseLight;
        private readonly List<Light> stationLights = new();
        private LineRenderer pulseTrail;
        private Vector3 pulseEnd;
        private float pulseAt = -10f;
        private Material suitMaterial, metalMaterial, crystalMaterial;
        private const float MissionDuration = 75f;
        private float remaining;
        private const float MaxEnergy = 100f;
        private const float GuardCost = 24f;
        private const float AttackWarning = 1.2f;
        private float shield, energy, attackAt, guardUntil, guardAt;
        private bool attackAnnounced;
        private string failureReason;
        private Texture2D shieldTexture, dangerTexture, energyTexture, meterTrack;
        private float elapsed;
        private float nextPulse;
        private float feedbackUntil;
        private string feedback = "";
        private GUIStyle title, body, button, eyebrow;
        private Texture2D panelTexture, brassTexture;
        private Transform previewRift;
        private static readonly Color Ice = new(0.34f, 0.93f, 1f);
        private static readonly Color Midnight = new(0.035f, 0.07f, 0.16f);
        private Material violet, cyan, amber, dark;
        private AudioClip pulseSound, clearSound;
        private AudioSource audioSource;
        private bool desktop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (SceneManager.GetActiveScene().name == "Arena" && FindFirstObjectByType<RiftGame>() == null)
                new GameObject("Failles AR").AddComponent<RiftGame>();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            viewCamera = Camera.main;
            raycasts = FindFirstObjectByType<ARRaycastManager>();
            session = FindFirstObjectByType<ARSession>();
            desktop = Application.isEditor || !Application.isMobilePlatform;
            if (desktop && viewCamera != null)
            {
                if (session != null) session.gameObject.SetActive(false);
                var manager = FindFirstObjectByType<ARPlaneManager>();
                if (manager != null) manager.enabled = false;
                if (raycasts != null) raycasts.enabled = false;
                var background = viewCamera.GetComponent<ARCameraBackground>();
                if (background != null) background.enabled = false;
                var tracking = viewCamera.GetComponent<TrackedPoseDriver>();
                if (tracking != null) tracking.enabled = false;
                viewCamera.transform.SetPositionAndRotation(new Vector3(0f, 1.1f, -3f),
                    Quaternion.Euler(7f, 0f, 0f));
                viewCamera.clearFlags = CameraClearFlags.SolidColor;
                viewCamera.backgroundColor = new Color(0.035f, 0.045f, 0.10f);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Sol de démonstration";
                floor.transform.position = new Vector3(0f, -0.055f, 2f);
                floor.transform.localScale = new Vector3(9f, 0.1f, 12f);
                floor.GetComponent<Renderer>().sharedMaterial = MakeMaterial(new Color(0.18f, 0.19f, 0.28f));
            }

            violet = MakeMaterial(new Color(0.54f, 0.28f, 1f));
            cyan = MakeMaterial(new Color(0.12f, 0.95f, 1f));
            amber = MakeMaterial(new Color(1f, 0.68f, 0.25f));
            dark = MakeMaterial(new Color(0.06f, 0.07f, 0.16f));
            audioSource = gameObject.AddComponent<AudioSource>();
            pulseSound = Tone("Impulsion", 480f, 0.12f);
            clearSound = Tone("Faille fermée", 740f, 0.27f);
            best = PlayerPrefs.GetInt("FaillesAR.Best", 0);
            suitMaterial = MakeLit(new Color(0.08f, 0.12f, 0.19f), 0.22f);
            metalMaterial = MakeLit(new Color(0.44f, 0.54f, 0.67f), 0.62f);
            crystalMaterial = MakeLit(new Color(0.30f, 0.68f, 0.95f), 0.64f);
            crystalMaterial.EnableKeyword("_EMISSION");
            crystalMaterial.SetColor("_EmissionColor", new Color(0.09f, 0.27f, 0.46f));
            crystalMesh = BuildCrystalMesh();
            if (viewCamera != null) BuildHands();
            if (desktop) BuildPreview();
        }

        private void BuildPreview()
        {
            var room = new GameObject("Observatoire de démonstration").transform;
            var wall = MakeLit(new Color(0.09f, 0.12f, 0.19f), 0.3f);
            var trim = MakeLit(new Color(0.21f, 0.29f, 0.40f), 0.43f);
            stationLights.Add(AccentLight(room, new Vector3(-1.9f, 1.3f, 0.7f), Ice, 2.4f, 5f));
            stationLights.Add(AccentLight(room, new Vector3(2f, 1.8f, 2.6f), new Color(0.67f, 0.32f, 1f), 2.0f, 5f));
            Shape(PrimitiveType.Cube, room, new Vector3(0, 1.5f, 4.8f), new Vector3(10, 3, 0.1f), wall);
            var grid = MakeMaterial(new Color(0.20f, 0.31f, 0.45f));
            for (int i = -9; i <= 9; i++)
            {
                Shape(PrimitiveType.Cube, room, new Vector3(i * 0.5f, 0.004f, 1f),
                    new Vector3(0.009f, 0.008f, 9f), grid);
                Shape(PrimitiveType.Cube, room, new Vector3(0f, 0.005f, i * 0.5f),
                    new Vector3(9f, 0.008f, 0.009f), grid);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 4; i++)
                {
                    var position = new Vector3(side * (2f + i * 0.32f), 0.55f, 1.1f + i);
                    Shape(PrimitiveType.Cube, room, position, new Vector3(0.42f, 1.1f, 0.42f), trim);
                    Shape(PrimitiveType.Cube, room, position + Vector3.up * 0.56f,
                        new Vector3(0.45f, 0.035f, 0.45f), side < 0 ? cyan : violet);
                }
            }

            previewRift = new GameObject("Faille de prévisualisation").transform;
            previewRift.SetParent(room, false);
            previewRift.position = new Vector3(0.65f, 0.012f, 0.8f);
            MakeFracture(previewRift);
            var monument = new GameObject("Signal suspendu").transform;
            monument.SetParent(previewRift, false);
            monument.localPosition = Vector3.up * 0.53f;
            MakePortal(monument);
        }

        private void MakeFracture(Transform parent)
        {
            var spine = new[]
            {
                new Vector3(-0.62f, 0f, 0.12f), new Vector3(-0.36f, 0f, -0.045f),
                new Vector3(-0.16f, 0f, 0.072f), new Vector3(0.04f, 0f, -0.09f),
                new Vector3(0.24f, 0f, -0.01f), new Vector3(0.39f, 0f, -0.17f),
                new Vector3(0.65f, 0f, -0.115f)
            };
            var vertices = new Vector3[spine.Length * 2];
            var triangles = new List<int>();
            float[] widths = { 0.008f, 0.045f, 0.105f, 0.12f, 0.065f, 0.035f, 0.008f };
            for (int i = 0; i < spine.Length; i++)
            {
                vertices[i * 2] = spine[i] + Vector3.forward * widths[i];
                vertices[i * 2 + 1] = spine[i] - Vector3.forward * widths[i] * 0.78f;
                if (i == spine.Length - 1) continue;
                int v = i * 2;
                triangles.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 });
            }

            var mesh = new Mesh { name = "Surface de la fissure", vertices = vertices, triangles = triangles.ToArray() };
            for (int i = 0; i < spine.Length - 1; i++)
            {
                Vector3 center = (spine[i] + spine[i + 1]) * 0.5f;
                float width = Mathf.Max(widths[i], widths[i + 1]);
                Shape(PrimitiveType.Sphere, parent, center + Vector3.up * 0.001f,
                    new Vector3(0.21f, 0.012f, width * 1.35f), i % 2 == 0 ? violet : cyan);
                Vector3 edge = vertices[i * 2] + new Vector3(0f, 0.021f, 0.047f);
                for (int j = 0; j < 2; j++)
                {
                    var fragment = Crystal(parent, edge + Vector3.right * j * 0.051f,
                        new Vector3(0.026f, 0.055f + j * 0.019f, 0.027f), j == 0 ? dark : violet);
                    fragment.localRotation = Quaternion.Euler(32f + i * 9f, i * 37f, -28f + j * 43f);
                }
            }
            mesh.RecalculateNormals();
            generatedMeshes.Add(mesh);
            var surface = new GameObject("Ouverture");
            surface.transform.SetParent(parent, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface.AddComponent<MeshRenderer>().sharedMaterial = dark;

            for (int edge = 0; edge < 2; edge++)
            {
                var rim = new Vector3[spine.Length];
                for (int i = 0; i < rim.Length; i++) rim[i] = vertices[i * 2 + edge] + Vector3.up * 0.004f;
                Trace(parent, rim, violet, 0.034f);
                Trace(parent, rim, cyan, 0.009f);
            }
            Trace(parent, new[] {spine[2], new Vector3(-0.24f, 0, 0.25f), new Vector3(-0.44f, 0, 0.31f)}, violet, 0.014f);
            Trace(parent, new[] {spine[4], new Vector3(0.16f, 0, 0.19f), new Vector3(0.30f, 0, 0.28f)}, cyan, 0.012f);
        }

        private void Trace(Transform parent, Vector3[] points, Material ink, float width)
        {
            var trail = new GameObject("Veine lumineuse").AddComponent<LineRenderer>();
            trail.transform.SetParent(parent, false);
            trail.useWorldSpace = false;
            trail.widthMultiplier = width;
            trail.sharedMaterial = ink;
            trail.positionCount = points.Length;
            trail.SetPositions(points);
        }

        private void MakePortal(Transform portal)
        {
            Trace(portal, new[] { new Vector3(0, -0.28f, 0), new Vector3(-0.16f, 0.1f, 0),
                new Vector3(0, 0.32f, 0), new Vector3(0.16f, 0.1f, 0), new Vector3(0, -0.28f, 0) }, cyan, 0.019f);
            var core = Shape(PrimitiveType.Sphere, portal, new Vector3(0, 0.07f, 0),
                new Vector3(0.14f, 0.27f, 0.09f), violet);
            core.localRotation = Quaternion.Euler(0, 0, 16f);
        }

        private Material MakeLit(Color color, float gloss)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", gloss);
            materials.Add(material);
            return material;
        }

        private static Light AccentLight(Transform parent, Vector3 position, Color color, float intensity, float range)
        {
            var light = new GameObject("Éclairage local").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        private void BuildHands()
        {
            handRig = new GameObject("Gants de confinement").transform;
            handRig.SetParent(viewCamera.transform, false);
            for (int i = 0; i < leftEquipment.Length; i++)
            {
                leftEquipment[i] = BuildGlove(-1f, i == 0);
                rightEquipment[i] = BuildGlove(1f, i == 0);
            }
            SelectEquipment(0);
            pulseLight = AccentLight(handRig, Vector3.zero, Ice, 0, 0.9f);
            pulseTrail = new GameObject("Traînée d’impulsion").AddComponent<LineRenderer>();
            pulseTrail.transform.SetParent(transform, false);
            pulseTrail.sharedMaterial = cyan;
            pulseTrail.positionCount = 2;
            pulseTrail.widthMultiplier = 0.026f;
            pulseTrail.enabled = false;
            handRig.gameObject.SetActive(false);
        }

        private void SelectEquipment(int index)
        {
            equipment = index;
            for (int i = 0; i < leftEquipment.Length; i++)
            {
                leftEquipment[i].gameObject.SetActive(i == equipment);
                rightEquipment[i].gameObject.SetActive(i == equipment);
            }
            leftGlove = leftEquipment[equipment];
            rightGlove = rightEquipment[equipment];
        }

        private void ToggleEquipment()
        {
            if (handRig == null || phase != Phase.Hunt) return;
            SelectEquipment((equipment + 1) % leftEquipment.Length);
            Show(IsIon ? "Ion équipé • rapide et précis" : "Braise équipé • ample et puissant");
        }

        private Transform BuildGlove(float side, bool ion)
        {
            Material trim = ion ? cyan : amber;
            var glove = new GameObject((ion ? "Ion" : "Braise") + (side < 0f ? " gauche" : " droit")).transform;
            glove.SetParent(handRig, false);
            Shape(PrimitiveType.Sphere, glove, Vector3.zero, new Vector3(0.11f, 0.055f, 0.13f), suitMaterial);
            Shape(PrimitiveType.Cube, glove, new Vector3(0, -0.006f, -0.076f),
                new Vector3(0.106f, 0.061f, 0.075f), metalMaterial);
            Shape(PrimitiveType.Cube, glove, new Vector3(0, 0.029f, -0.041f),
                new Vector3(0.075f, 0.012f, 0.036f), trim);
            Shape(PrimitiveType.Sphere, glove, new Vector3(-side * 0.061f, 0.005f, 0.011f),
                new Vector3(0.032f, 0.035f, 0.062f), suitMaterial).localRotation = Quaternion.Euler(0, -side * 27f, 0);
            for (int i = 0; i < 4; i++)
            {
                float length = i == 1 ? 0.09f : 0.071f;
                float x = (i - 1.5f) * 0.024f;
                Shape(PrimitiveType.Sphere, glove, new Vector3(x, -0.005f, 0.063f),
                    new Vector3(0.022f, 0.025f, length), suitMaterial);
                Shape(PrimitiveType.Sphere, glove, new Vector3(x, 0.009f, 0.059f),
                    new Vector3(0.021f, 0.011f, 0.024f), metalMaterial);
            }
            var casing = Shape(PrimitiveType.Cube, glove, new Vector3(0, 0.027f, -0.019f),
                new Vector3(ion ? 0.075f : 0.099f, 0.019f, 0.045f), metalMaterial);
            casing.localRotation = Quaternion.Euler(0, 0, side * 9f);
            for (int j = 0; j < 3; j++)
            {
                var rib = Shape(PrimitiveType.Cube, glove, new Vector3(0, -0.013f, -0.059f - j * 0.016f),
                    new Vector3(0.103f + 0.004f * j, 0.060f, 0.005f), suitMaterial);
                rib.localRotation = Quaternion.Euler(-8f, 0, 0);
                for (int k = -1; k <= 1; k += 2)
                    Shape(PrimitiveType.Sphere, glove, new Vector3(k * 0.037f, 0.026f, -0.054f - j * 0.013f),
                        Vector3.one * 0.008f, trim);
            }
            for (int j = 0; j < 4; j++)
            {
                float x = (j - 1.5f) * 0.024f;
                var plate = Shape(PrimitiveType.Cube, glove, new Vector3(x, 0.012f, 0.083f),
                    new Vector3(0.016f, 0.009f, 0.015f), j % 2 == 0 ? metalMaterial : suitMaterial);
                plate.localRotation = Quaternion.Euler(-12f, 0, 0);
            }
            if (ion)
            {
                Trace(glove, new[] { new Vector3(-0.035f, 0.038f, -0.033f), new Vector3(0f, 0.038f, -0.009f),
                    new Vector3(0.035f, 0.038f, -0.033f) }, trim, 0.004f);
            }
            else
            {
                for (int j = -1; j <= 1; j += 2)
                {
                    var fin = Shape(PrimitiveType.Cube, glove, new Vector3(j * 0.052f, 0.025f, -0.023f),
                        new Vector3(0.017f, 0.024f, 0.066f), metalMaterial);
                    fin.localRotation = Quaternion.Euler(0f, j * 12f, -j * 17f);
                    Shape(PrimitiveType.Cube, glove, new Vector3(j * 0.051f, 0.039f, -0.016f),
                        new Vector3(0.008f, 0.006f, 0.052f), trim);
                }
            }
            return glove;
        }

        private void AnimateHands()
        {
            if (handRig == null) return;
            bool visible = phase == Phase.Hunt || phase == Phase.Seal;
            handRig.gameObject.SetActive(visible);
            float age = Time.unscaledTime - pulseAt;
            pulseTrail.enabled = visible && age < 0.14f;
            if (!visible) return;

            float recoil = 1f - Mathf.Clamp01(age / 0.25f);
            float idle = Mathf.Sin(Time.unscaledTime * 2.2f) * 0.008f;
            float brace = Mathf.Clamp01((guardUntil - elapsed) / 0.18f);
            leftGlove.localPosition = new Vector3(-0.19f + brace * 0.09f, -0.21f + idle + brace * 0.13f, 0.49f + brace * 0.10f);
            rightGlove.localPosition = new Vector3(0.19f - recoil * 0.045f,
                -0.21f + idle + recoil * 0.065f, 0.50f + recoil * 0.08f);
            leftGlove.localRotation = Quaternion.Euler(-17 - 37f * brace, 18 + 20f * brace, -13);
            rightGlove.localRotation = Quaternion.Euler(-14 - recoil * 30f, -16, 12);
            pulseLight.intensity = recoil * (IsIon ? 3.2f : 4.3f);
            pulseLight.color = IsIon ? Ice : new Color(1f, 0.52f, 0.22f);
            pulseLight.transform.position = rightGlove.TransformPoint(new Vector3(0, 0, 0.10f));
            if (pulseTrail.enabled)
            {
                pulseTrail.SetPosition(0, rightGlove.TransformPoint(new Vector3(0, 0, 0.09f)));
                pulseTrail.SetPosition(1, pulseEnd);
                pulseTrail.widthMultiplier = Mathf.Lerp(0.004f, IsIon ? 0.022f : 0.055f, recoil);
            }
        }

        private Material MakeMaterial(Color color)
        {
            var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            materials.Add(material);
            return material;
        }

        private static AudioClip Tone(string name, float pitch, float duration)
        {
            const int sampleRate = 22050;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Sin(Mathf.PI * i / count);
                samples[i] = 0.24f * envelope * Mathf.Sin(2f * Mathf.PI * (pitch * t + 180f * t * t));
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void PlaceArena()
        {
            if (viewCamera == null) return;
            Vector3 center = Vector3.zero;
            if (!desktop)
            {
                if (raycasts == null || !raycasts.Raycast(viewCamera.pixelRect.center, hits, TrackableType.PlaneWithinPolygon))
                {
                    Show("Approche-toi d’une surface plane et vise-la.");
                    return;
                }
                center = hits[0].pose.position;
            }

            if (arena != null) Destroy(arena);
            foreach (var light in stationLights)
            {
                light.intensity = 0.85f;
                light.color = Ice;
            }
            creatures.Clear();
            arena = new GameObject("Arène");
            arena.transform.position = center;
            Vector3 direction = Vector3.ProjectOnPlane(center - viewCamera.transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.001f) arena.transform.rotation = Quaternion.LookRotation(direction);

            var portal = new GameObject("Faille");
            rift = portal.transform;
            rift.SetParent(arena.transform, false);
            rift.localPosition = new Vector3(0f, 0.38f, 0.32f);
            fracture = new GameObject("Fissure au sol").transform;
            fracture.SetParent(arena.transform, false);
            fracture.localPosition = new Vector3(0f, 0.012f, 0.32f);
            MakeFracture(fracture);
            shockwave = new GameObject("Onde de confinement").transform;
            shockwave.SetParent(arena.transform, false);
            shockwave.localPosition = fracture.localPosition + Vector3.up * 0.024f;
            shockwave.localRotation = Quaternion.Euler(90f, 0f, 0f);
            MakeRing(shockwave, 0.8f, amber, 0.014f);
            MakeRing(shockwave, 0.72f, cyan, 0.01f);
            shockwave.gameObject.SetActive(false);
            shockAt = -10f;
            fracture.localScale = new Vector3(1f, 1f, 0.025f);
            MakePortal(rift);
            riftLight = AccentLight(arena.transform, rift.localPosition, Ice, 1.4f, 1.6f);
            if (previewRift != null) previewRift.gameObject.SetActive(false);
            defeated = sealHits = score = streak = charge = 0;
            wave = 1;
            elapsed = 0f;
            pulseAt = -10f;
            SpawnWave();
            remaining = MissionDuration;
            shield = energy = 100f;
            attackAt = 7f;
            guardAt = guardUntil = -10f;
            attackAnnounced = false;
            failureReason = "";
            elapsed = nextPulse = 0f;
            phase = Phase.Hunt;
            Show("Vise une créature et appuie sur Impulsion.");
        }

        private void MakeRing(Transform parent, float radius, Material material, float thickness)
        {
            var line = new GameObject("Anneau").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = thickness;
            line.sharedMaterial = material;
            line.positionCount = 48;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = 2f * Mathf.PI * i / line.positionCount;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
        }

        private Transform Shape(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var shape = GameObject.CreatePrimitive(type);
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            shape.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(shape.GetComponent<Collider>());
            return shape.transform;
        }

        private Mesh BuildCrystalMesh()
        {
            const int sides = 6;
            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                ring[i] = new Vector3(Mathf.Cos(angle) * 0.5f, 0.10f * (i % 2), Mathf.Sin(angle) * 0.5f);
            }
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                int index = vertices.Count;
                vertices.AddRange(new[] { a, b, c });
                triangles.AddRange(new[] { index, index + 1, index + 2 });
            }
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = ring[i], b = ring[(i + 1) % sides];
                Face(a, new Vector3(0.07f, 0.60f, 0), b);
                Face(a, b, new Vector3(-0.03f, -0.47f, 0.06f));
            }
            var mesh = new Mesh { name = "Cristal taillé" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            generatedMeshes.Add(mesh);
            return mesh;
        }

        private Transform Crystal(Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var shard = new GameObject("Éclat facetté");
            shard.transform.SetParent(parent, false);
            shard.transform.localPosition = position;
            shard.transform.localScale = scale;
            shard.AddComponent<MeshFilter>().sharedMesh = crystalMesh;
            shard.AddComponent<MeshRenderer>().sharedMaterial = material;
            return shard.transform;
        }

        private void SpawnWave()
        {
            SpawnCreature(0, cyan, wave == 3 ? 3 : 2);
            SpawnCreature(1, violet, 2);
            SpawnCreature(2, amber, wave >= 2 ? 3 : 2);
        }

        private void SpawnCreature(int index, Material material, int health)
        {
            var root = new GameObject("Créature lumineuse " + (index + 1)).transform;
            root.SetParent(arena.transform, false);
            float size = index == 1 ? 0.33f : 0.27f;
            var shell = Crystal(root, Vector3.zero, new Vector3(0.18f, size, 0.19f), crystalMaterial);
            shell.localRotation = Quaternion.Euler(12f, 22f, index == 0 ? -15f : 15f);
            var orbit = new GameObject("Couronne").transform;
            orbit.SetParent(root, false);
            orbit.localRotation = Quaternion.Euler(57f, 0f, 0f);
            MakeRing(orbit, 0.18f, material, 0.008f);
            int shardCount = 3 + index;
            for (int i = 0; i < shardCount; i++)
            {
                float angle = i * Mathf.PI * 2f / shardCount;
                var fragment = Crystal(root, new Vector3(Mathf.Cos(angle) * 0.14f, Mathf.Sin(angle) * 0.13f, 0),
                    new Vector3(0.067f, 0.19f - 0.013f * i, 0.065f), i % 2 == 0 ? material : crystalMaterial);
                fragment.localRotation = Quaternion.Euler(20, i * 40f, angle * Mathf.Rad2Deg - 90f);
            }
            Shape(PrimitiveType.Sphere, root, new Vector3(0f, 0.026f, -0.09f), Vector3.one * 0.052f, material);
            root.localPosition = new Vector3(0f, 0.025f, 0.32f);
            root.localScale = Vector3.zero;
            creatures.Add(new Creature { Body = root, Index = index, Health = health,
                EmergesAt = elapsed + 0.18f + index * 0.22f, Crown = orbit });
        }

        private void Update()
        {
            if (viewCamera == null) return;
            if (previewRift != null && previewRift.gameObject.activeSelf)
                previewRift.localScale = Vector3.one * (0.96f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f));
            if (desktop && Keyboard.current != null)
            {
                var keyboard = Keyboard.current;
                float yaw = (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
                float pitch = (keyboard.downArrowKey.isPressed ? 1f : 0f) - (keyboard.upArrowKey.isPressed ? 1f : 0f);
                viewCamera.transform.Rotate(Vector3.up, yaw * 55f * Time.deltaTime, Space.World);
                viewCamera.transform.Rotate(Vector3.right, pitch * 55f * Time.deltaTime, Space.Self);
                if (keyboard.spaceKey.wasPressedThisFrame) Pulse();
                if (keyboard.qKey.wasPressedThisFrame) Overload();
                if (keyboard.eKey.wasPressedThisFrame) ToggleEquipment();
                if (keyboard.leftShiftKey.wasPressedThisFrame) Guard();
            }

            AnimateHands();
            if (shockwave != null)
            {
                float age = Time.unscaledTime - shockAt;
                bool expanding = age < 0.56f;
                shockwave.gameObject.SetActive(expanding);
                if (expanding) shockwave.localScale = Vector3.one * Mathf.Lerp(0.08f, 1.3f, age / 0.56f);
            }
            if (phase == Phase.Closing)
            {
                closureTime += Time.deltaTime;
                float open = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(closureTime / 1.1f));
                fracture.localScale = new Vector3(Mathf.Max(0.02f, open), 1f, Mathf.Max(0.013f, open));
                rift.localScale = Vector3.one * open;
                riftLight.intensity = 2.5f * open;
                foreach (var light in stationLights)
                {
                    light.intensity = Mathf.Lerp(0.85f, 2.7f, 1f - open);
                    light.color = Color.Lerp(Ice, new Color(1f, 0.72f, 0.39f), 1f - open);
                }
                if (closureTime >= 1.1f)
                {
                    fracture.gameObject.SetActive(false);
                    rift.gameObject.SetActive(false);
                    riftLight.enabled = false;
                    audioSource.PlayOneShot(clearSound);
                    Burst(fracture.position + Vector3.up * 0.06f, amber);
                    Finish(Phase.Won);
                }
                return;
            }
            if (phase != Phase.Hunt && phase != Phase.Seal) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;
            elapsed += Time.deltaTime;
            remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            if (remaining <= 0f)
            {
                failureReason = "Le temps est écoulé et la faille est encore ouverte.";
                Finish(Phase.Lost);
                return;
            }
            energy = Mathf.Min(MaxEnergy, energy + 16f * Time.deltaTime);
            if (phase == Phase.Hunt) UpdateRiftAttack();
            if (phase == Phase.Lost) return;
            foreach (var creature in creatures)
            {
                float offset = creature.Index - 1f;
                float t = elapsed * (1.35f + wave * 0.28f + creature.Index * 0.25f) + creature.Index;
                Vector3 flight = new Vector3(offset * 0.42f + Mathf.Sin(t) * 0.19f,
                    0.48f + Mathf.Sin(t * 1.2f) * 0.11f, -0.16f + Mathf.Cos(t) * 0.13f);
                float emergence = Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01((elapsed - creature.EmergesAt) / 0.65f));
                creature.Body.localPosition = Vector3.Lerp(new Vector3(0, 0.025f, 0.32f), flight, emergence);
                creature.Body.localScale = Vector3.one * emergence;
                creature.Crown.Rotate(Vector3.forward, (32f + 14f * creature.Index) * Time.deltaTime, Space.Self);
                creature.Body.rotation = Quaternion.LookRotation(creature.Body.position - viewCamera.transform.position);
            }
            rift.Rotate(Vector3.up, 18f * Time.deltaTime, Space.World);
            fracture.localScale = new Vector3(1f, 1f,
                Mathf.Lerp(0.025f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.85f))));
            float scale = 1f + Mathf.Sin(elapsed * 5f) * 0.09f;
            rift.localScale = Vector3.one * scale;
            if (riftLight != null)
            {
                bool warning = phase == Phase.Hunt && attackAt - elapsed <= AttackWarning;
                riftLight.color = warning ? new Color(1f, 0.23f, 0.43f) : Ice;
                riftLight.intensity = warning ? 2.2f : 1.35f + 0.45f * Mathf.Sin(elapsed * 4f);
            }
        }

        private bool AimedAt(Vector3 target, float radius, out float distance)
        {
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 delta = target - ray.origin;
            distance = Vector3.Dot(delta, ray.direction);
            return distance > 0f && (delta - ray.direction * distance).sqrMagnitude < radius * radius;
        }

        private void UpdateRiftAttack()
        {
            if (elapsed < attackAt)
            {
                if (!attackAnnounced && attackAt - elapsed <= AttackWarning)
                {
                    attackAnnounced = true;
                    Burst(rift.position, amber);
                }
                return;
            }

            bool blocked = elapsed <= guardUntil;
            bool perfect = blocked && elapsed - guardAt <= 0.35f;
            shockAt = Time.unscaledTime;
            if (blocked)
            {
                Burst(fracture.position + Vector3.up * 0.12f, cyan);
                if (perfect)
                {
                    shield = Mathf.Min(100f, shield + 12f);
                    charge = Mathf.Min(ChargeNeeded, charge + 2);
                    score += 150;
                    Show("Parade parfaite : +150 pts, bouclier et surcharge rechargés.");
                }
                else Show("Onde bloquée");
            }
            else
            {
                shield = Mathf.Max(0f, shield - (14f + wave * 4f));
                streak = 0;
                Show("Onde subie : bouclier affaibli");
                if (shield <= 0f)
                {
                    failureReason = "Le bouclier a cédé sous une onde de la faille.";
                    Finish(Phase.Lost);
                    return;
                }
            }

            attackAt = elapsed + Mathf.Max(3.8f, 7f - wave * 0.85f);
            attackAnnounced = false;
        }

        private void Guard()
        {
            if (phase != Phase.Hunt || elapsed < guardUntil) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;
            if (energy < GuardCost)
            {
                Show("Énergie insuffisante pour parer.");
                return;
            }
            energy -= GuardCost;
            guardAt = elapsed;
            guardUntil = elapsed + 0.62f;
            Show("Parade active");
        }

        private void Pulse()
        {
            if ((phase != Phase.Hunt && phase != Phase.Seal) || Time.unscaledTime < nextPulse) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;
            if (energy < (IsIon ? 7f : 15f))
            {
                Show("Énergie faible. Laisse les gants se recharger.");
                return;
            }
            energy -= IsIon ? 7f : 15f;
            nextPulse = Time.unscaledTime + (IsIon ? 0.27f : 0.61f);
            pulseTrail.sharedMaterial = IsIon ? cyan : amber;
            audioSource.PlayOneShot(pulseSound);
            pulseAt = Time.unscaledTime;
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            pulseEnd = ray.GetPoint(4f);
            if (phase == Phase.Seal)
            {
                if (!AimedAt(rift.position, 0.32f, out _))
                {
                    Show("Vise le centre de la faille.");
                    return;
                }
                pulseEnd = rift.position;
                sealHits++;
                Show($"Scellement : {sealHits}/3");
                if (sealHits == 3)
                {
                    Burst(rift.position, cyan);
                    score += 300 + Mathf.CeilToInt(remaining) * 10;
                    closureTime = 0f;
                    shockAt = Time.unscaledTime;
                    phase = Phase.Closing;
                }
                return;
            }

            int hit = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < creatures.Count; i++)
            {
                if (elapsed >= creatures[i].EmergesAt + 0.28f && AimedAt(creatures[i].Body.position, IsIon ? 0.145f : 0.225f, out float distance) && distance < nearest)
                {
                    nearest = distance;
                    hit = i;
                }
            }
            if (hit < 0)
            {
                streak = 0;
                Show("Combo perdu");
                return;
            }

            var creature = creatures[hit];
            pulseEnd = creature.Body.position;
            streak++;
            charge = Mathf.Min(ChargeNeeded, charge + 1);
            int multiplier = 1 + Mathf.Min(streak / 4, 4);
            score += 25 * multiplier;
            Burst(creature.Body.position, creature.Health > 1 ? amber : cyan);
            creature.Health -= IsIon ? 1 : 2;
            if (creature.Health > 0)
            {
                Show("Touchée ! Encore une impulsion.");
                return;
            }
            Defeat(hit, multiplier);
            AdvanceWaveIfEmpty();
        }

        private void Overload()
        {
            if (phase != Phase.Hunt || charge < ChargeNeeded || Time.unscaledTime < nextPulse) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;

            charge = 0;
            shockAt = Time.unscaledTime;
            nextPulse = Time.unscaledTime + 0.55f;
            pulseAt = Time.unscaledTime;
            pulseEnd = fracture.position;
            audioSource.PlayOneShot(clearSound);
            pulseTrail.sharedMaterial = amber;
            Burst(fracture.position + Vector3.up * 0.2f, amber);
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                var creature = creatures[i];
                if (elapsed < creature.EmergesAt) continue;
                Burst(creature.Body.position, amber);
                if (--creature.Health == 0) Defeat(i, 1);
            }
            Show("Surcharge : toutes les anomalies apparues sont touchées.");
            AdvanceWaveIfEmpty();
        }

        private void Defeat(int index, int multiplier)
        {
            Destroy(creatures[index].Body.gameObject);
            creatures.RemoveAt(index);
            defeated++;
            score += 100 * multiplier;
            Show($"Anomalie dissipée  •  combo x{multiplier}");
        }

        private void AdvanceWaveIfEmpty()
        {
            if (creatures.Count != 0) return;
            if (wave < WaveCount)
            {
                wave++;
                attackAt = Mathf.Max(attackAt, elapsed + AttackWarning + 0.35f);
                attackAnnounced = false;
                SpawnWave();
                Show($"Vague {wave}/{WaveCount}  •  les anomalies accélèrent");
            }
            else
            {
                phase = Phase.Seal;
                Show("Vise la faille. Trois impulsions pour la fermer.");
            }
        }

        private void Finish(Phase outcome)
        {
            phase = outcome;
            if (score <= best) return;
            best = score;
            PlayerPrefs.SetInt("FaillesAR.Best", best);
            PlayerPrefs.Save();
        }

        private void Burst(Vector3 position, Material material)
        {
            var burst = new GameObject("Éclats lumineux");
            burst.transform.SetParent(arena.transform);
            burst.transform.position = position;
            var particles = burst.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = false;
            main.duration = 0.15f;
            main.startLifetime = 0.35f;
            main.startSpeed = 0.95f;
            main.startSize = 0.045f;
            main.maxParticles = 20;
            var emission = particles.emission;
            emission.rateOverTime = 0f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.04f;
            burst.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            particles.Emit(16);
            Destroy(burst, 0.7f);
        }

        private void Show(string message)
        {
            feedback = message;
            feedbackUntil = Time.unscaledTime + 2.5f;
        }

        private static Texture2D Solid(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private void OnGUI()
        {
            if (title == null)
            {
                panelTexture = Solid(new Color(0.073f, 0.076f, 0.070f, 0.92f));
                brassTexture = Solid(new Color(0.86f, 0.72f, 0.49f));
                shieldTexture = Solid(new Color(0.49f, 0.75f, 0.62f));
                dangerTexture = Solid(new Color(0.97f, 0.54f, 0.25f));
                energyTexture = Solid(new Color(0.61f, 0.72f, 0.87f));
                meterTrack = Solid(new Color(0.16f, 0.22f, 0.33f));
                title = new GUIStyle(GUI.skin.label) { fontSize = 39, fontStyle = FontStyle.Bold, wordWrap = true };
                title.normal.textColor = Color.white;
                body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
                body.normal.textColor = new Color(0.92f, 0.90f, 0.82f);
                eyebrow = new GUIStyle(body) { fontSize = 13, fontStyle = FontStyle.Bold };
                eyebrow.normal.textColor = new Color(0.89f, 0.77f, 0.56f);
                button = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold };
                button.normal.background = button.hover.background = button.active.background = brassTexture;
                button.normal.textColor = button.hover.textColor = button.active.textColor = Midnight;
            }

            Rect safe = Screen.safeArea;
            float scale = Mathf.Max(0.1f, Mathf.Min(safe.width / 820f, safe.height / 420f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float x = safe.x / scale + 16f;
            float y = (Screen.height - safe.yMax) / scale + 16f;
            float width = safe.width / scale - 32f;
            float height = safe.height / scale - 32f;

            if (phase == Phase.Setup || phase == Phase.Won || phase == Phase.Lost)
            {
                var panel = new Rect(x, y + (height - 320f) / 2f, Mathf.Min(width, 420f), 320f);
                GUI.DrawTexture(panel, panelTexture);
                GUI.DrawTexture(new Rect(panel.x, panel.y, 3f, panel.height), brassTexture);
                GUILayout.BeginArea(new Rect(panel.x + 23f, panel.y + 20f, panel.width - 46f, panel.height - 40f));
                GUILayout.Label("OBSERVATOIRE DU DÉTROIT   ·   TANGER", eyebrow);
                GUILayout.Label(phase == Phase.Won ? "Station sauvée" : phase == Phase.Lost ? "Signal perdu" : "FAILLES AR", title);
                GUILayout.Space(8f);
                GUILayout.Label(phase == Phase.Won ? "Les trois vagues ont été dissipées. La faille est scellée."
                    : phase == Phase.Lost ? failureReason
                    : "Sous l’observatoire, le sol s’ouvre. Les créatures aspirent la lumière des balises. Scelle la fissure avant que la station ne s’éteigne.", body);
                GUILayout.Label(phase == Phase.Setup ? $"RECORD  {best:N0}" : $"SCORE  {score:N0}   /   RECORD  {best:N0}", eyebrow);
                GUILayout.FlexibleSpace();
                GUILayout.Label(desktop ? "Flèches : viser  •  Espace : impulsion  •  Maj : parade  •  E : gant  •  Q : surcharge" : "Vise une surface dégagée pour placer la faille. Change de gant pendant la mission.", eyebrow);
                GUILayout.Space(8f);
                if (GUILayout.Button(phase == Phase.Setup ? "Lancer la mission" : "Rejouer", button, GUILayout.Height(48f)))
                    PlaceArena();
                if (Time.unscaledTime < feedbackUntil && phase == Phase.Setup) GUILayout.Label(feedback, body);
                GUILayout.EndArea();
                return;
            }

            float right = x + width;
            var statusPanel = new Rect(x, y, 252f, 67f);
            GUI.DrawTexture(statusPanel, panelTexture);
            GUI.DrawTexture(new Rect(x, y, 252f, 2f), brassTexture);
            string objective = phase == Phase.Closing ? "Scellement" : phase == Phase.Seal
                ? $"Sceller la faille  {sealHits}/3" : $"Vague {wave}/{WaveCount}  ·  {defeated}/{CreatureCount} dissipées";
            GUI.Label(new Rect(x + 11f, y + 5f, 230f, 23f), "OBSERVATOIRE DU DÉTROIT", eyebrow);
            GUI.Label(new Rect(x + 11f, y + 29f, 230f, 27f), objective, body);
            GUI.DrawTexture(new Rect(x, y + 64f, 252f * (remaining / MissionDuration), 3f), brassTexture);

            var scorePanel = new Rect(right - 285f, y, 285f, 67f);
            GUI.DrawTexture(scorePanel, panelTexture);
            GUI.DrawTexture(new Rect(scorePanel.x, y, 285f, 2f), brassTexture);
            GUI.Label(new Rect(scorePanel.x + 10f, y + 5f, 130f, 22f), $"{Mathf.CeilToInt(remaining):00} s  ·  SCORE", eyebrow);
            GUI.Label(new Rect(scorePanel.x + 10f, y + 28f, 130f, 27f),
                $"{score:N0}  ×{1 + Mathf.Min(streak / 4, 4)}", body);
            Meter(new Rect(x, y + 76f, 158f, 33f), "BOUCLIER", shield, shield < 35f ? dangerTexture : shieldTexture);
            Meter(new Rect(x, y + 113f, 158f, 33f), "ÉNERGIE", energy, energyTexture);
            if (phase == Phase.Hunt && attackAt - elapsed <= AttackWarning)
            {
                var warning = new Rect(x + (width - 270f) / 2f, y + 82f, 270f, 36f);
                GUI.DrawTexture(warning, panelTexture);
                GUI.DrawTexture(new Rect(warning.x, warning.yMax - 3f,
                    warning.width * Mathf.Clamp01((attackAt - elapsed) / AttackWarning), 3f), dangerTexture);
                GUI.Label(new Rect(warning.x + 10f, warning.y + 4f, 252f, 26f), "ONDE IMMINENTE — PARE !", body);
            }

            float midX = Screen.width / scale * 0.5f;
            float midY = Screen.height / scale * 0.5f;
            GUI.DrawTexture(new Rect(midX - 14f, midY - 1f, 8f, 2f), brassTexture);
            GUI.DrawTexture(new Rect(midX + 6f, midY - 1f, 8f, 2f), brassTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY - 13f, 2f, 7f), brassTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY + 6f, 2f, 7f), brassTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY - 1f, 2f, 2f), brassTexture);
            bool tracked = phase != Phase.Closing && (desktop || ARSession.state == ARSessionState.SessionTracking);
            GUI.Label(new Rect(x, y + height - 46f, width - 345f, 46f),
                phase == Phase.Closing ? "La fissure se referme…" : !tracked ? "Suivi suspendu. Oriente l’iPhone vers la surface."
                : Time.unscaledTime < feedbackUntil ? feedback : "", body);
            bool wasEnabled = GUI.enabled;
            if (phase == Phase.Hunt && GUI.Button(new Rect(x + width - 158f, y + 10f, 145f, 43f),
                $"Gant : {EquipmentName}", button)) ToggleEquipment();
            GUI.enabled = wasEnabled && tracked;
            if (phase == Phase.Hunt)
            {
                GUI.enabled = wasEnabled && tracked && charge >= ChargeNeeded;
                if (GUI.Button(new Rect(x + width - 327f, y + height - 53f, 153f, 53f),
                    charge >= ChargeNeeded ? "Surcharge" : $"Charge {charge}/{ChargeNeeded}", button)) Overload();
                GUI.enabled = wasEnabled && tracked;
            }
            if (phase == Phase.Hunt)
            {
                GUI.enabled = wasEnabled && tracked && energy >= GuardCost && elapsed >= guardUntil;
                if (GUI.Button(new Rect(x + width - 160f, y + height - 111f, 160f, 48f), "Parade", button)) Guard();
            }
            GUI.enabled = wasEnabled && tracked;
            if (GUI.Button(new Rect(x + width - 160f, y + height - 53f, 160f, 53f), "Impulsion", button)) Pulse();
            GUI.enabled = wasEnabled;
        }

        private void Meter(Rect bounds, string label, float value, Texture2D foreground)
        {
            GUI.DrawTexture(bounds, panelTexture);
            GUI.Label(new Rect(bounds.x + 7f, bounds.y + 2f, bounds.width - 14f, 20f),
                $"{label}  {Mathf.CeilToInt(value):00}%", eyebrow);
            var track = new Rect(bounds.x + 8f, bounds.y + 23f, bounds.width - 16f, 5f);
            GUI.DrawTexture(track, meterTrack);
            const int segments = 10;
            float pitch = track.width / segments;
            for (int i = 0; i < segments; i++)
            {
                float fill = Mathf.Clamp01(value / 10f - i);
                if (fill <= 0f) break;
                GUI.DrawTexture(new Rect(track.x + i * pitch, track.y, (pitch - 2f) * fill, track.height), foreground);
            }
        }

        private void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            foreach (var mesh in generatedMeshes) Destroy(mesh);
            if (panelTexture != null) Destroy(panelTexture);
            if (shieldTexture != null) Destroy(shieldTexture);
            if (dangerTexture != null) Destroy(dangerTexture);
            if (energyTexture != null) Destroy(energyTexture);
            if (meterTrack != null) Destroy(meterTrack);
            if (brassTexture != null) Destroy(brassTexture);
            if (pulseSound != null) Destroy(pulseSound);
            if (clearSound != null) Destroy(clearSound);
        }
    }
}
