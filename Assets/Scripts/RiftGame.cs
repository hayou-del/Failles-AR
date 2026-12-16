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
        private readonly List<Mesh> generatedMeshes = new();
        private float closureTime;
        private int defeated;
        private int sealHits;
        private int wave, score, streak, best;
        private const int WaveCount = 3;
        private const int CreatureCount = 9;
        private Transform handRig, leftGlove, rightGlove;
        private Light riftLight, pulseLight;
        private readonly List<Light> stationLights = new();
        private LineRenderer pulseTrail;
        private Vector3 pulseEnd;
        private float pulseAt = -10f;
        private Material suitMaterial, metalMaterial, crystalMaterial;
        private const float MissionDuration = 75f;
        private float remaining;
        private float elapsed;
        private float nextPulse;
        private float feedbackUntil;
        private string feedback = "";
        private GUIStyle title, body, button, eyebrow;
        private Texture2D panelTexture, accentTexture;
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
            leftGlove = BuildGlove(-1f);
            rightGlove = BuildGlove(1f);
            pulseLight = AccentLight(rightGlove, new Vector3(0, 0, 0.10f), Ice, 0, 0.9f);
            pulseTrail = new GameObject("Traînée d’impulsion").AddComponent<LineRenderer>();
            pulseTrail.transform.SetParent(transform, false);
            pulseTrail.sharedMaterial = cyan;
            pulseTrail.positionCount = 2;
            pulseTrail.widthMultiplier = 0.026f;
            pulseTrail.enabled = false;
            handRig.gameObject.SetActive(false);
        }

        private Transform BuildGlove(float side)
        {
            var glove = new GameObject(side < 0f ? "Gant gauche" : "Gant droit").transform;
            glove.SetParent(handRig, false);
            Shape(PrimitiveType.Sphere, glove, Vector3.zero, new Vector3(0.11f, 0.055f, 0.13f), suitMaterial);
            Shape(PrimitiveType.Cube, glove, new Vector3(0, -0.006f, -0.076f),
                new Vector3(0.106f, 0.061f, 0.075f), metalMaterial);
            Shape(PrimitiveType.Cube, glove, new Vector3(0, 0.029f, -0.041f),
                new Vector3(0.075f, 0.012f, 0.036f), cyan);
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
            leftGlove.localPosition = new Vector3(-0.19f, -0.21f + idle, 0.49f);
            rightGlove.localPosition = new Vector3(0.19f - recoil * 0.045f,
                -0.21f + idle + recoil * 0.065f, 0.50f + recoil * 0.08f);
            leftGlove.localRotation = Quaternion.Euler(-17, 18, -13);
            rightGlove.localRotation = Quaternion.Euler(-14 - recoil * 30f, -16, 12);
            pulseLight.intensity = recoil * 3.2f;
            if (pulseTrail.enabled)
            {
                pulseTrail.SetPosition(0, rightGlove.TransformPoint(new Vector3(0, 0, 0.09f)));
                pulseTrail.SetPosition(1, pulseEnd);
                pulseTrail.widthMultiplier = Mathf.Lerp(0.004f, 0.026f, recoil);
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
            fracture.localScale = new Vector3(1f, 1f, 0.025f);
            MakePortal(rift);
            riftLight = AccentLight(arena.transform, rift.localPosition, Ice, 1.4f, 1.6f);
            if (previewRift != null) previewRift.gameObject.SetActive(false);
            defeated = sealHits = score = streak = 0;
            wave = 1;
            elapsed = 0f;
            pulseAt = -10f;
            SpawnWave();
            remaining = MissionDuration;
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
            var shell = Shape(PrimitiveType.Cube, root, Vector3.zero, new Vector3(0.19f, 0.19f, 0.19f), crystalMaterial);
            shell.localRotation = Quaternion.Euler(30f, 35f, 45f);
            Shape(PrimitiveType.Sphere, root, new Vector3(0, -0.03f, -0.10f),
                new Vector3(0.17f, 0.13f, 0.056f), dark);
            var orbit = new GameObject("Couronne").transform;
            orbit.SetParent(root, false);
            orbit.localRotation = Quaternion.Euler(57f, 0f, 0f);
            MakeRing(orbit, 0.19f, material, 0.012f);
            Shape(PrimitiveType.Sphere, root, new Vector3(-0.047f, 0.035f, -0.105f), Vector3.one * 0.045f, dark);
            Shape(PrimitiveType.Sphere, root, new Vector3(0.047f, 0.035f, -0.105f), Vector3.one * 0.045f, dark);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * Mathf.PI * 2f / 5f;
                Shape(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.16f,
                    Vector3.one * 0.037f, material);
            }
            root.localPosition = new Vector3(0f, 0.025f, 0.32f);
            root.localScale = Vector3.zero;
            creatures.Add(new Creature { Body = root, Index = index, Health = health,
                EmergesAt = elapsed + 0.18f + index * 0.22f });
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
            }

            AnimateHands();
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
                Finish(Phase.Lost);
                return;
            }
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
                creature.Body.rotation = Quaternion.LookRotation(creature.Body.position - viewCamera.transform.position);
            }
            rift.Rotate(Vector3.up, 18f * Time.deltaTime, Space.World);
            fracture.localScale = new Vector3(1f, 1f,
                Mathf.Lerp(0.025f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.85f))));
            float scale = 1f + Mathf.Sin(elapsed * 5f) * 0.09f;
            rift.localScale = Vector3.one * scale;
            if (riftLight != null) riftLight.intensity = 1.35f + 0.45f * Mathf.Sin(elapsed * 4f);
        }

        private bool AimedAt(Vector3 target, float radius, out float distance)
        {
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 delta = target - ray.origin;
            distance = Vector3.Dot(delta, ray.direction);
            return distance > 0f && (delta - ray.direction * distance).sqrMagnitude < radius * radius;
        }

        private void Pulse()
        {
            if ((phase != Phase.Hunt && phase != Phase.Seal) || Time.unscaledTime < nextPulse) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;
            nextPulse = Time.unscaledTime + 0.32f;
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
                    phase = Phase.Closing;
                }
                return;
            }

            int hit = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < creatures.Count; i++)
            {
                if (elapsed >= creatures[i].EmergesAt + 0.28f && AimedAt(creatures[i].Body.position, 0.18f, out float distance) && distance < nearest)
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
            int multiplier = 1 + Mathf.Min(streak / 4, 4);
            score += 25 * multiplier;
            Burst(creature.Body.position, creature.Health > 1 ? amber : cyan);
            if (--creature.Health > 0)
            {
                Show("Touchée ! Encore une impulsion.");
                return;
            }
            Destroy(creature.Body.gameObject);
            creatures.RemoveAt(hit);
            defeated++;
            score += 100 * multiplier;
            Show($"+{125 * multiplier}  •  combo x{multiplier}");
            if (creatures.Count != 0) return;
            if (wave < WaveCount)
            {
                wave++;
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
                panelTexture = Solid(new Color(0.035f, 0.07f, 0.15f, 0.94f));
                accentTexture = Solid(Ice);
                title = new GUIStyle(GUI.skin.label) { fontSize = 39, fontStyle = FontStyle.Bold, wordWrap = true };
                title.normal.textColor = Color.white;
                body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
                body.normal.textColor = new Color(0.81f, 0.87f, 0.96f);
                eyebrow = new GUIStyle(body) { fontSize = 13, fontStyle = FontStyle.Bold };
                eyebrow.normal.textColor = Ice;
                button = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold };
                button.normal.background = button.hover.background = button.active.background = accentTexture;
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
                GUI.DrawTexture(new Rect(panel.x, panel.y, 3f, panel.height), accentTexture);
                GUILayout.BeginArea(new Rect(panel.x + 23f, panel.y + 20f, panel.width - 46f, panel.height - 40f));
                GUILayout.Label("AUBE SUR LE DÉTROIT", eyebrow);
                GUILayout.Label(phase == Phase.Won ? "Station sauvée" : phase == Phase.Lost ? "Signal perdu" : "FAILLES AR", title);
                GUILayout.Space(8f);
                GUILayout.Label(phase == Phase.Won ? "Les trois vagues ont été dissipées. La faille est scellée."
                    : phase == Phase.Lost ? "La faille est encore ouverte. Recommence la mission."
                    : "Sous l’observatoire, le sol s’ouvre. Les créatures aspirent la lumière des balises. Scelle la fissure avant que la station ne s’éteigne.", body);
                GUILayout.Label(phase == Phase.Setup ? $"RECORD  {best:N0}" : $"SCORE  {score:N0}   /   RECORD  {best:N0}", eyebrow);
                GUILayout.FlexibleSpace();
                GUILayout.Label(desktop ? "Flèches : viser   •   Espace : impulsion" : "Vise une surface dégagée pour placer la faille.", eyebrow);
                GUILayout.Space(8f);
                if (GUILayout.Button(phase == Phase.Setup ? "Lancer la mission" : "Rejouer", button, GUILayout.Height(48f)))
                    PlaceArena();
                if (Time.unscaledTime < feedbackUntil && phase == Phase.Setup) GUILayout.Label(feedback, body);
                GUILayout.EndArea();
                return;
            }

            GUI.DrawTexture(new Rect(x, y, width, 70f), panelTexture);
            GUI.Label(new Rect(x + 14f, y + 7f, width - 28f, 24f), "FAILLES AR  /  " + (phase == Phase.Seal ? "FERMER LE PORTAIL" : "DISSIPER LES CRÉATURES"), eyebrow);
            GUI.Label(new Rect(x + 14f, y + 31f, width - 28f, 29f),
                $"{Mathf.CeilToInt(remaining):00} s   /   {score:N0} pts   /   x{1 + Mathf.Min(streak / 4, 4)}   /   " + (phase == Phase.Seal ? $"Portail {sealHits}/3" : $"Vague {wave}/{WaveCount}   •   {defeated}/{CreatureCount}"), body);
            GUI.DrawTexture(new Rect(x, y + 67f, width * (remaining / MissionDuration), 3f), accentTexture);

            float midX = Screen.width / scale * 0.5f;
            float midY = Screen.height / scale * 0.5f;
            GUI.DrawTexture(new Rect(midX - 13f, midY - 1f, 26f, 2f), accentTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY - 13f, 2f, 26f), accentTexture);
            bool tracked = phase != Phase.Closing && (desktop || ARSession.state == ARSessionState.SessionTracking);
            GUI.Label(new Rect(x, y + height - 46f, width - 185f, 46f),
                phase == Phase.Closing ? "La fissure se referme…" : !tracked ? "Suivi suspendu. Oriente l’iPhone vers la surface."
                : Time.unscaledTime < feedbackUntil ? feedback : "", body);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && tracked;
            if (GUI.Button(new Rect(x + width - 160f, y + height - 53f, 160f, 53f), "Impulsion", button)) Pulse();
            GUI.enabled = wasEnabled;
        }

        private void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            foreach (var mesh in generatedMeshes) Destroy(mesh);
            if (panelTexture != null) Destroy(panelTexture);
            if (accentTexture != null) Destroy(accentTexture);
            if (pulseSound != null) Destroy(pulseSound);
            if (clearSound != null) Destroy(clearSound);
        }
    }
}
