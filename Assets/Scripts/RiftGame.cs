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
        private GUIStyle title, body, button;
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
                if (session != null) session.enabled = false;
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
            MakeRing(rift, 0.36f, violet);
            MakeRing(rift, 0.28f, cyan);
            SpawnCreature(0, cyan);
            SpawnCreature(1, violet);
            SpawnCreature(2, amber);
            defeated = sealHits = 0;
            remaining = MissionDuration;
            elapsed = nextPulse = 0f;
            phase = Phase.Hunt;
            Show("Vise une créature et appuie sur Impulsion.");
        }

        private void MakeRing(Transform parent, float radius, Material material)
        {
            var line = new GameObject("Anneau").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = 0.024f;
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
            Shape(PrimitiveType.Sphere, root, Vector3.zero, Vector3.one * 0.24f, material);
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

        private void OnGUI()
        {
            title ??= new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, wordWrap = true };
            body ??= new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            button ??= new GUIStyle(GUI.skin.button) { fontSize = 19, fontStyle = FontStyle.Bold };
            title.normal.textColor = Color.white;
            body.normal.textColor = Color.white;
            float scale = Mathf.Max(0.5f, Mathf.Min(Screen.width / 820f, Screen.height / 390f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            Rect safe = Screen.safeArea;
            float x = safe.x / scale + 12f;
            float y = (Screen.height - safe.yMax) / scale + 10f;
            float width = safe.width / scale - 24f;
            float height = safe.height / scale - 20f;
            bool active = phase == Phase.Hunt || phase == Phase.Seal;

            if (active)
            {
                GUI.Label(new Rect(x, y, width, 45f), $"FAILLES AR   {Mathf.CeilToInt(remaining):00} s   •   {defeated}/3", title);
                string objective = phase == Phase.Seal ? $"Sceller la faille  {sealHits}/3" : "Repère et dissipe les créatures.";
                GUI.Label(new Rect(x, y + 43f, width, 34f), objective, body);
            }

            if (phase == Phase.Setup || phase == Phase.Won || phase == Phase.Lost)
            {
                GUILayout.BeginArea(new Rect(x, y, Mathf.Min(width, 475f), height), GUI.skin.box);
                GUILayout.Label(phase == Phase.Won ? "Faille refermée !" : phase == Phase.Lost ? "Temps écoulé" : "FAILLES AR", title);
                GUILayout.Label(desktop ? "Aperçu Unity : flèches pour viser, Espace pour lancer une impulsion."
                    : "Reste sur place. Oriente l’iPhone vers une surface dégagée.", body);
                if (GUILayout.Button(phase == Phase.Setup ? "Placer la faille" : "Rejouer", button, GUILayout.Height(50f)))
                    PlaceArena();
                if (Time.unscaledTime < feedbackUntil) GUILayout.Label(feedback, body);
                GUILayout.EndArea();
                return;
            }

            float midX = Screen.width / scale * 0.5f;
            float midY = Screen.height / scale * 0.5f;
            GUI.DrawTexture(new Rect(midX - 10f, midY - 1f, 20f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(midX - 1f, midY - 10f, 2f, 20f), Texture2D.whiteTexture);
            bool tracked = desktop || ARSession.state == ARSessionState.SessionTracking;
            GUI.Label(new Rect(x, y + height - 42f, width - 200f, 44f),
                !tracked ? "Suivi suspendu. Oriente l’iPhone vers la surface."
                : Time.unscaledTime < feedbackUntil ? feedback : "", body);
            GUI.enabled = tracked;
            if (GUI.Button(new Rect(x + width - 165f, y + height - 57f, 165f, 57f), "Impulsion", button)) Pulse();
            GUI.enabled = true;
        }

        private void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            if (pulseSound != null) Destroy(pulseSound);
            if (clearSound != null) Destroy(clearSound);
        }
    }
}
