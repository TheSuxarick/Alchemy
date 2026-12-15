using UnityEngine;
using UnityEngine.SceneManagement;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Ambient wind: a few pixel leaves tumbling across the screen and faint, barely visible
    /// wind streaks. Purely cosmetic, camera-relative, and bootstraps itself into any scene
    /// that has a "WorldGrid" (the gameplay world), so no scene edits are needed.
    /// </summary>
    public sealed class WindAmbience2D : MonoBehaviour
    {
        private const float PixelSize = 1f / 16f; // Sprout Lands art is 16 PPU.
        private const int SortingOrder = 40;      // Above world props and projectiles, below UI canvases.

        [Header("Wind")]
        [SerializeField] private Vector2 windDirection = new Vector2(1f, -0.18f);
        [SerializeField] private float baseWindSpeed = 1.1f;
        [SerializeField] private float gustStrength = 0.9f;
        [SerializeField] private float gustFrequency = 0.12f;

        [Header("Leaves")]
        [SerializeField] private int maxLeaves = 14;
        [SerializeField] private float leavesPerSecond = 1.1f;

        [Header("Wind lines")]
        [SerializeField] private int maxLines = 4;
        [SerializeField] private float linesPerSecond = 0.45f;
        [SerializeField, Range(0f, 1f)] private float lineAlpha = 0.3f;

        // Leaf palettes sampled from the Sprout Lands trees so the leaves sit in the same art style.
        // Order: outline, shade, mid, light, highlight.
        private static readonly Color32[][] LeafPalettes =
        {
            new[] { C(95, 122, 121), C(110, 150, 123), C(151, 187, 141), C(174, 212, 152), C(194, 224, 153) }, // tree green
            new[] { C(95, 122, 121), C(126, 168, 128), C(174, 212, 152), C(194, 224, 153), C(214, 236, 176) }, // fresh green
            new[] { C(150, 112, 88), C(198, 150, 98), C(226, 188, 118), C(240, 212, 146), C(248, 228, 172) },  // dry yellow
            new[] { C(140, 92, 84), C(186, 118, 90), C(214, 150, 108), C(232, 178, 128), C(242, 202, 156) },   // autumn orange
        };

        // Short helper to make a solid color.
        private static Color32 C(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        // Hand-drawn tumble frames, 6x5 pixels, authored top row first.
        // o outline, s shade, m mid, l light, h highlight, . empty.
        private const int LeafW = 6, LeafH = 5;
        private static readonly string[][] LeafFrames =
        {
            new[] { "...oo.", ".oohlo", "olllmo", "olmso.", ".oo..." }, // 0 face
            new[] { "...o..", "..olo.", ".olmo.", ".oso..", ".o...." }, // 1 turning
            new[] { "....o.", "...o..", "..o...", ".o....", "......" }, // 2 edge-on
            new[] { "...o..", "..omo.", ".omso.", ".oso..", ".o...." }, // 3 turning (back)
            new[] { "...oo.", ".oomso", "ommmso", "omsso.", ".oo..." }, // 4 back side
        };

        // One full tumble: face -> edge -> back (mirrored) -> edge -> face.
        private static readonly int[] TumbleFrames = { 0, 1, 2, 3, 4, 3, 2, 1 };
        private static readonly bool[] TumbleMirror = { false, false, false, true, true, true, false, false };

        private struct Leaf
        {
            public bool Active;
            public Transform Tr;
            public SpriteRenderer Sr;
            public Vector2 Velocity;
            public float Age;
            public float Life;
            public float SwayPhase;
            public float SwayFreq;
            public Vector2 Pos;
            public int Palette;
            public float TumblePhase;
            public float TumbleSpeed;
            public bool BaseFlipX;
            public float Weight;
        }

        private struct WindLine
        {
            public bool Active;
            public LineRenderer Lr;
            public Vector2 Origin;
            public float Age;
            public float Life;
            public float Length;
            public float Speed;
            public float Amplitude;
            public float Phase;
            public float CurlAt;
        }

        private const int LinePoints = 14;

        private Leaf[] _leaves;
        private WindLine[] _lines;
        private Sprite[,] _leafSprites; // [palette, frame]
        private Material _lineMaterial;
        private Camera _cam;
        private float _leafSpawnAcc;
        private float _lineSpawnAcc;
        private float _gustSeed;
        private readonly Vector3[] _pointBuffer = new Vector3[LinePoints];
        private readonly Gradient _lineGradient = new Gradient();
        private readonly GradientColorKey[] _lineColorKeys =
        {
            new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f)
        };
        private readonly GradientAlphaKey[] _lineAlphaKeys = new GradientAlphaKey[4];

        public float CurrentWindSpeed { get; private set; }

        // Hooks into scene loading so wind is added to gameplay scenes.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreateFor(SceneManager.GetActiveScene());
        }

        // Runs after each scene loads.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryCreateFor(scene);

        // Adds the wind object if the scene has a "WorldGrid" and no wind yet.
        private static void TryCreateFor(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            if (FindAnyObjectByType<WindAmbience2D>() != null) return;
            if (GameObject.Find("WorldGrid") == null) return;

            var go = new GameObject("WindAmbience");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<WindAmbience2D>();
        }

        // Builds leaf sprites, makes all leaf and line objects, and adds some leaves at start.
        private void Awake()
        {
            _gustSeed = Random.value * 100f;
            BuildLeafSprites();

            _lineMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };

            _leaves = new Leaf[maxLeaves];
            for (int i = 0; i < _leaves.Length; i++)
            {
                var go = new GameObject("Leaf");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = SortingOrder;
                go.SetActive(false);
                _leaves[i].Tr = go.transform;
                _leaves[i].Sr = sr;
            }

            _lines = new WindLine[maxLines];
            for (int i = 0; i < _lines.Length; i++)
            {
                var go = new GameObject("WindLine");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = LinePoints;
                lr.widthMultiplier = PixelSize;
                lr.numCapVertices = 0;
                lr.numCornerVertices = 0;
                lr.sharedMaterial = _lineMaterial;
                lr.sortingOrder = SortingOrder - 1;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                go.SetActive(false);
                _lines[i].Lr = lr;
            }

            // Pre-warm so the screen isn't empty on the first second.
            _cam = Camera.main;
            if (_cam != null)
            {
                for (int i = 0; i < maxLeaves / 2; i++) SpawnLeaf(prewarm: true);
            }
        }

        // Frees the material, textures and sprites made at runtime.
        private void OnDestroy()
        {
            if (_lineMaterial != null) Destroy(_lineMaterial);
            if (_leafSprites != null)
            {
                foreach (var s in _leafSprites)
                {
                    if (s == null) continue;
                    Destroy(s.texture);
                    Destroy(s);
                }
            }
        }

        // Changes wind strength over time (gusts) and spawns and moves leaves and lines.
        private void Update()
        {
            if (_cam == null)
            {
                _cam = Camera.main;
                if (_cam == null) return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return; // paused

            float t = Time.time;
            float gust = Mathf.PerlinNoise(_gustSeed, t * gustFrequency);   // 0..1
            gust = Mathf.SmoothStep(0f, 1f, gust);
            CurrentWindSpeed = baseWindSpeed + gust * gustStrength;
            float gust01 = gust;

            _leafSpawnAcc += dt * leavesPerSecond * Mathf.Lerp(0.4f, 1.6f, gust01);
            while (_leafSpawnAcc >= 1f)
            {
                _leafSpawnAcc -= 1f;
                SpawnLeaf(prewarm: false);
            }

            // Wind lines mostly show up during gusts so they stay subtle.
            _lineSpawnAcc += dt * linesPerSecond * Mathf.Lerp(0.15f, 1.8f, gust01);
            while (_lineSpawnAcc >= 1f)
            {
                _lineSpawnAcc -= 1f;
                SpawnLine();
            }

            UpdateLeaves(dt, t);
            UpdateLines(dt);
        }

        // ---------- Leaves ----------

        // Turns on a free leaf at the screen edge (or anywhere on start) with random look.
        private void SpawnLeaf(bool prewarm)
        {
            int slot = -1;
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (!_leaves[i].Active) { slot = i; break; }
            }
            if (slot < 0) return;

            GetViewRect(out Vector2 min, out Vector2 max);
            Vector2 dir = windDirection.normalized;
            Vector2 pos;

            if (prewarm)
            {
                pos = new Vector2(Random.Range(min.x, max.x), Random.Range(min.y, max.y));
            }
            else
            {
                // Mostly enter from the upwind edge, sometimes appear mid-screen (as if shaken loose from a tree).
                const float margin = 0.6f;
                if (Random.value < 0.7f)
                {
                    float x = dir.x >= 0f ? min.x - margin : max.x + margin;
                    pos = new Vector2(x, Random.Range(min.y, max.y + 1.5f));
                }
                else
                {
                    pos = new Vector2(Random.Range(min.x, max.x), Random.Range(min.y + 1f, max.y));
                }
            }

            ref Leaf leaf = ref _leaves[slot];
            leaf.Active = true;
            leaf.Age = prewarm ? Random.Range(0f, 3f) : 0f;
            leaf.Life = Random.Range(7f, 12f);
            leaf.Weight = Random.Range(0.75f, 1.25f);
            leaf.Velocity = dir * baseWindSpeed / leaf.Weight;
            leaf.SwayPhase = Random.value * Mathf.PI * 2f;
            leaf.SwayFreq = Random.Range(1.2f, 2.4f);
            leaf.TumblePhase = Random.value;
            leaf.TumbleSpeed = Random.Range(0.6f, 1.2f); // tumbles per second at base wind
            leaf.Pos = pos;

            // Mostly green leaves; dry/autumn ones are the occasional accent.
            float roll = Random.value;
            leaf.Palette = roll < 0.45f ? 0 : roll < 0.8f ? 1 : roll < 0.92f ? 2 : 3;

            // Only 90-degree orientations, so pixels stay square and on the grid.
            leaf.BaseFlipX = Random.value < 0.5f;
            leaf.Sr.flipY = Random.value < 0.3f;
            leaf.Tr.rotation = Quaternion.Euler(0f, 0f, 90f * Random.Range(0, 4));
            leaf.Tr.localScale = Vector3.one;
            leaf.Sr.sprite = _leafSprites[leaf.Palette, 0];
            leaf.Sr.flipX = leaf.BaseFlipX;
            leaf.Sr.color = new Color(1f, 1f, 1f, 0f);
            leaf.Tr.position = new Vector3(pos.x, pos.y, 0f);
            leaf.Tr.gameObject.SetActive(true);
        }

        // Moves leaves with the wind, flips through tumble frames, fades them, and hides them when done.
        private void UpdateLeaves(float dt, float t)
        {
            GetViewRect(out Vector2 min, out Vector2 max);
            Vector2 dir = windDirection.normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            for (int i = 0; i < _leaves.Length; i++)
            {
                ref Leaf leaf = ref _leaves[i];
                if (!leaf.Active) continue;

                leaf.Age += dt;

                // Ease toward the current wind velocity; lighter leaves react faster.
                Vector2 target = dir * (CurrentWindSpeed / leaf.Weight);
                leaf.Velocity = Vector2.Lerp(leaf.Velocity, target, dt * 1.5f / leaf.Weight);

                // Flutter: side-to-side sway plus a gentle downward "falling" drift.
                float sway = Mathf.Sin(t * leaf.SwayFreq + leaf.SwayPhase);
                Vector2 flutter = perp * (sway * 0.55f) + Vector2.down * 0.18f * leaf.Weight;

                leaf.Pos += (leaf.Velocity + flutter) * dt;
                Vector2 p = leaf.Pos;
                leaf.Tr.position = new Vector3(p.x, p.y, 0f);

                // Tumble through the hand-drawn frames; faster in gusts.
                float windFactor = CurrentWindSpeed / Mathf.Max(0.01f, baseWindSpeed);
                leaf.TumblePhase += dt * leaf.TumbleSpeed * windFactor / leaf.Weight;
                int step = (int)(Mathf.Repeat(leaf.TumblePhase, 1f) * TumbleFrames.Length) % TumbleFrames.Length;
                leaf.Sr.sprite = _leafSprites[leaf.Palette, TumbleFrames[step]];
                leaf.Sr.flipX = leaf.BaseFlipX ^ TumbleMirror[step];

                float fadeIn = Mathf.Clamp01(leaf.Age / 0.6f);
                float fadeOut = Mathf.Clamp01((leaf.Life - leaf.Age) / 1.2f);
                leaf.Sr.color = new Color(1f, 1f, 1f, Mathf.Min(fadeIn, fadeOut));

                bool offScreen = p.x > max.x + 1.5f || p.x < min.x - 1.5f || p.y < min.y - 1.5f || p.y > max.y + 2.5f;
                if (leaf.Age >= leaf.Life || offScreen)
                {
                    leaf.Active = false;
                    leaf.Tr.gameObject.SetActive(false);
                }
            }
        }

        // ---------- Wind lines ----------

        // Turns on a free wind line at a random spot.
        private void SpawnLine()
        {
            int slot = -1;
            for (int i = 0; i < _lines.Length; i++)
            {
                if (!_lines[i].Active) { slot = i; break; }
            }
            if (slot < 0) return;

            GetViewRect(out Vector2 min, out Vector2 max);

            ref WindLine line = ref _lines[slot];
            line.Active = true;
            line.Age = 0f;
            line.Life = Random.Range(1.4f, 2.2f);
            line.Length = Random.Range(1.6f, 3.2f);
            line.Speed = CurrentWindSpeed * Random.Range(3.2f, 4.2f);
            line.Amplitude = Random.Range(0.06f, 0.14f);
            line.Phase = Random.value * Mathf.PI * 2f;
            line.CurlAt = Random.value < 0.35f ? Random.Range(0.45f, 0.75f) : -1f;
            line.Origin = new Vector2(
                Random.Range(min.x - 1f, max.x - 2f),
                Random.Range(min.y + 0.5f, max.y - 0.5f));

            line.Lr.gameObject.SetActive(true);
            UpdateLineShape(ref line);
        }

        // Ages wind lines and hides them when done.
        private void UpdateLines(float dt)
        {
            for (int i = 0; i < _lines.Length; i++)
            {
                ref WindLine line = ref _lines[i];
                if (!line.Active) continue;

                line.Age += dt;
                if (line.Age >= line.Life)
                {
                    line.Active = false;
                    line.Lr.gameObject.SetActive(false);
                    continue;
                }

                UpdateLineShape(ref line);
            }
        }

        // Draws the wavy line (sometimes with a curl) and fades it in and out.
        private void UpdateLineShape(ref WindLine line)
        {
            Vector2 dir = windDirection.normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            float n = line.Age / line.Life; // 0..1

            // The streak "draws in" from its tail then "draws out" from its head, like a brush stroke.
            float head = Mathf.Clamp01(n * 1.6f);
            float tail = Mathf.Clamp01((n - 0.35f) * 1.6f);
            if (head - tail < 0.02f) tail = head - 0.02f;

            float travel = line.Age * line.Speed * 0.35f;

            for (int k = 0; k < LinePoints; k++)
            {
                float u = Mathf.Lerp(tail, head, k / (float)(LinePoints - 1));
                float along = u * line.Length + travel;
                float wave = Mathf.Sin(u * Mathf.PI * 2f + line.Phase) * line.Amplitude;

                Vector2 p = line.Origin + dir * along + perp * wave;

                // Optional small loop near the end, the classic stylized gust curl.
                if (line.CurlAt > 0f && u > line.CurlAt)
                {
                    float c = (u - line.CurlAt) / (1f - line.CurlAt);
                    float ang = c * Mathf.PI * 1.6f;
                    float r = 0.22f;
                    Vector2 center = line.Origin + dir * (line.CurlAt * line.Length + travel) + perp * r;
                    Vector2 curl = center + (-perp * Mathf.Cos(ang) + dir * Mathf.Sin(ang)) * r;
                    p = Vector2.Lerp(p, curl, Mathf.SmoothStep(0f, 1f, c * 2f));
                }

                _pointBuffer[k] = new Vector3(p.x, p.y, 0f);
            }

            line.Lr.SetPositions(_pointBuffer);

            float env = Mathf.Sin(n * Mathf.PI); // fade in/out over its life
            float a = lineAlpha * env;
            _lineAlphaKeys[0] = new GradientAlphaKey(0f, 0f);
            _lineAlphaKeys[1] = new GradientAlphaKey(a, 0.3f);
            _lineAlphaKeys[2] = new GradientAlphaKey(a, 0.75f);
            _lineAlphaKeys[3] = new GradientAlphaKey(0f, 1f);
            _lineGradient.SetKeys(_lineColorKeys, _lineAlphaKeys);
            line.Lr.colorGradient = _lineGradient;
        }

        // ---------- Helpers ----------

        // Returns the world area the camera can see.
        private void GetViewRect(out Vector2 min, out Vector2 max)
        {
            if (_cam == null)
            {
                min = new Vector2(-9f, -5f);
                max = new Vector2(9f, 5f);
                return;
            }

            float h = _cam.orthographicSize;
            float w = h * _cam.aspect;
            Vector3 c = _cam.transform.position;
            min = new Vector2(c.x - w, c.y - h);
            max = new Vector2(c.x + w, c.y + h);
        }

        // Makes the small pixel leaf sprites from the text drawings and color palettes.
        private void BuildLeafSprites()
        {
            _leafSprites = new Sprite[LeafPalettes.Length, LeafFrames.Length];
            var px = new Color32[LeafW * LeafH];

            for (int p = 0; p < LeafPalettes.Length; p++)
            {
                Color32[] pal = LeafPalettes[p];
                for (int f = 0; f < LeafFrames.Length; f++)
                {
                    string[] rows = LeafFrames[f];
                    for (int y = 0; y < LeafH; y++)
                    {
                        string row = rows[LeafH - 1 - y]; // rows are authored top-down
                        for (int x = 0; x < LeafW; x++)
                        {
                            px[y * LeafW + x] = row[x] switch
                            {
                                'o' => pal[0],
                                's' => pal[1],
                                'm' => pal[2],
                                'l' => pal[3],
                                'h' => pal[4],
                                _ => new Color32(0, 0, 0, 0),
                            };
                        }
                    }

                    var tex = new Texture2D(LeafW, LeafH, TextureFormat.RGBA32, false)
                    {
                        name = $"Proc_Leaf_{p}_{f}",
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    tex.SetPixels32(px);
                    tex.Apply();

                    // Pivot on an exact texel corner so the leaf turns cleanly around a pixel.
                    var pivot = new Vector2(3f / LeafW, 2f / LeafH);
                    var sprite = Sprite.Create(tex, new Rect(0, 0, LeafW, LeafH), pivot, 16f);
                    sprite.name = tex.name;
                    sprite.hideFlags = HideFlags.HideAndDontSave;
                    _leafSprites[p, f] = sprite;
                }
            }
        }
    }
}
