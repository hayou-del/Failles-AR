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
        private enum Phase { Setup, Hunt, Seal, Won, Lost }

        private sealed class Creature
        {
            public Transform Body;
            public int Health;
            public int Index;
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
        private int defeated;
        private int sealHits;
        private const float MissionDuration = 45f;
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
            if (desktop) BuildPreview();
        }

        private void BuildPreview()
        {
            var room = new GameObject("Observatoire de démonstration").transform;
            var wall = MakeMaterial(Midnight);
            var trim = MakeMaterial(new Color(0.13f, 0.23f, 0.38f));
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
            previewRift.position = new Vector3(0.65f, 0.91f, 0.8f);
            MakePortal(previewRift);
        }

        private void MakePortal(Transform portal)
        {
            MakeRing(portal, 0.40f, violet, 0.045f);
            MakeRing(portal, 0.345f, cyan, 0.024f);
            MakeRing(portal, 0.29f, violet, 0.012f);
            Shape(PrimitiveType.Sphere, portal, Vector3.zero, new Vector3(0.52f, 0.52f, 0.025f), dark);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                Vector3 direction = new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                var mote = Shape(PrimitiveType.Cube, portal, direction * (0.45f + 0.035f * (i % 3)),
                    new Vector3(0.028f, 0.067f, 0.025f), i % 3 == 0 ? amber : cyan);
                mote.localRotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg - 90f);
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
            creatures.Clear();
            arena = new GameObject("Arène");
            arena.transform.position = center;
            Vector3 direction = Vector3.ProjectOnPlane(center - viewCamera.transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.001f) arena.transform.rotation = Quaternion.LookRotation(direction);

            var portal = new GameObject("Faille");
            rift = portal.transform;
            rift.SetParent(arena.transform, false);
            rift.localPosition = new Vector3(0f, 0.48f, 0.32f);
            MakePortal(rift);
            if (previewRift != null) previewRift.gameObject.SetActive(false);
            SpawnCreature(0, cyan);
            SpawnCreature(1, violet);
            SpawnCreature(2, amber);
            defeated = sealHits = 0;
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

        private void SpawnCreature(int index, Material material)
        {
            var root = new GameObject("Créature lumineuse " + (index + 1)).transform;
            root.SetParent(arena.transform, false);
            var shell = Shape(PrimitiveType.Cube, root, Vector3.zero, new Vector3(0.19f, 0.19f, 0.19f), material);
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
            creatures.Add(new Creature { Body = root, Index = index, Health = 2 });
        }

        private void Update()
        {
            if (viewCamera == null) return;
            if (previewRift != null && previewRift.gameObject.activeSelf)
                previewRift.Rotate(Vector3.forward, 15f * Time.deltaTime, Space.Self);
            if (desktop && Keyboard.current != null)
            {
                var keyboard = Keyboard.current;
                float yaw = (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
                float pitch = (keyboard.downArrowKey.isPressed ? 1f : 0f) - (keyboard.upArrowKey.isPressed ? 1f : 0f);
                viewCamera.transform.Rotate(Vector3.up, yaw * 55f * Time.deltaTime, Space.World);
                viewCamera.transform.Rotate(Vector3.right, pitch * 55f * Time.deltaTime, Space.Self);
                if (keyboard.spaceKey.wasPressedThisFrame) Pulse();
            }

            if (phase != Phase.Hunt && phase != Phase.Seal) return;
            if (!desktop && ARSession.state != ARSessionState.SessionTracking) return;
            elapsed += Time.deltaTime;
            remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            if (remaining <= 0f)
            {
                phase = Phase.Lost;
                return;
            }
            foreach (var creature in creatures)
            {
                float offset = creature.Index - 1f;
                float t = elapsed * (1.6f + creature.Index * 0.25f) + creature.Index;
                creature.Body.localPosition = new Vector3(offset * 0.42f + Mathf.Sin(t) * 0.19f,
                    0.48f + Mathf.Sin(t * 1.2f) * 0.11f, -0.16f + Mathf.Cos(t) * 0.13f);
                creature.Body.rotation = Quaternion.LookRotation(creature.Body.position - viewCamera.transform.position);
            }
            rift.Rotate(Vector3.forward, 32f * Time.deltaTime, Space.Self);
            float scale = 1f + Mathf.Sin(elapsed * 5f) * 0.09f;
            rift.localScale = Vector3.one * scale;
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
            if (phase == Phase.Seal)
            {
                if (!AimedAt(rift.position, 0.32f, out _))
                {
                    Show("Vise le centre de la faille.");
                    return;
                }
                sealHits++;
                Show($"Scellement : {sealHits}/3");
                if (sealHits == 3)
                {
                    Burst(rift.position, cyan);
                    rift.gameObject.SetActive(false);
                    audioSource.PlayOneShot(clearSound);
                    phase = Phase.Won;
                }
                return;
            }

            int hit = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < creatures.Count; i++)
            {
                if (AimedAt(creatures[i].Body.position, 0.18f, out float distance) && distance < nearest)
                {
                    nearest = distance;
                    hit = i;
                }
            }
            if (hit < 0)
            {
                Show("Impulsion manquée");
                return;
            }

            var creature = creatures[hit];
            Burst(creature.Body.position, creature.Health > 1 ? amber : cyan);
            if (--creature.Health > 0)
            {
                Show("Touchée ! Encore une impulsion.");
                return;
            }
            Destroy(creature.Body.gameObject);
            creatures.RemoveAt(hit);
            defeated++;
            Show($"{defeated}/3 créatures dissipées");
            if (defeated == 3)
            {
                phase = Phase.Seal;
                Show("Vise la faille. Trois impulsions pour la fermer.");
            }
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
                GUILayout.Label("OBSERVATOIRE  /  PROTOCOLE DE CONFINEMENT", eyebrow);
                GUILayout.Label(phase == Phase.Won ? "Station sauvée" : phase == Phase.Lost ? "Signal perdu" : "FAILLES AR", title);
                GUILayout.Space(8f);
                GUILayout.Label(phase == Phase.Won ? "Les trois anomalies ont été dissipées. La faille est scellée."
                    : phase == Phase.Lost ? "La faille est encore ouverte. Recommence la mission."
                    : "Une faille brouille les balises de l’observatoire. Dissipe les trois créatures lumineuses, puis referme le portail avant la fin du chrono.", body);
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
                $"{Mathf.CeilToInt(remaining):00} s   •   " + (phase == Phase.Seal ? $"Impulsions  {sealHits}/3" : $"Créatures  {defeated}/3"), body);
            GUI.DrawTexture(new Rect(x, y + 67f, width * (remaining / MissionDuration), 3f), accentTexture);

            float midX = Screen.width / scale * 0.5f;
            float midY = Screen.height / scale * 0.5f;
            GUI.DrawTexture(new Rect(midX - 13f, midY - 1f, 26f, 2f), accentTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY - 13f, 2f, 26f), accentTexture);
            bool tracked = desktop || ARSession.state == ARSessionState.SessionTracking;
            GUI.Label(new Rect(x, y + height - 46f, width - 185f, 46f),
                !tracked ? "Suivi suspendu. Oriente l’iPhone vers la surface."
                : Time.unscaledTime < feedbackUntil ? feedback : "", body);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && tracked;
            if (GUI.Button(new Rect(x + width - 160f, y + height - 53f, 160f, 53f), "Impulsion", button)) Pulse();
            GUI.enabled = wasEnabled;
        }

        private void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            if (panelTexture != null) Destroy(panelTexture);
            if (accentTexture != null) Destroy(accentTexture);
            if (pulseSound != null) Destroy(pulseSound);
            if (clearSound != null) Destroy(clearSound);
        }
    }
}
