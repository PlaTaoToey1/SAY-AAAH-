using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(200)]
public sealed class TreatmentVisualFeedback : MonoBehaviour
{
    public enum Tool { Drill, Sickle, SalivaInjection, Pilers }

    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private SpriteRenderer drill;
    [SerializeField] private SpriteRenderer sickle;
    [SerializeField] private SpriteRenderer salivaInjection;
    [SerializeField] private SpriteRenderer pilers;

    private const float ExitTime = 0.22f;
    private const float ReturnTime = 0.28f;
    private const float AwayTime = 0.32f;
    private const float MissTime = 0.32f;
    private const float ShakeDistance = 0.105f;

    private sealed class ToolMotion
    {
        public SpriteRenderer Renderer;
        public Vector3 Rest;
        public Vector3 From;
        public Vector3 Away;
        public float Elapsed;
        public bool Playing;
    }

    private struct Tint
    {
        public SpriteRenderer Renderer;
        public SpriteWarpRig Warp;
        public Color Original;
        public Color Applied;
    }

    private ToolMotion[] tools;
    private readonly HashSet<SpriteRenderer> missSprites = new HashSet<SpriteRenderer>();
    private readonly List<Tint> appliedTints = new List<Tint>();
    private float missElapsed = MissTime;
    private Vector3 cameraOffset;

    private void Awake()
    {
        tools = new[] { CreateMotion(drill), CreateMotion(sickle), CreateMotion(salivaInjection), CreateMotion(pilers) };
    }

    public void PlayTool(Tool tool)
    {
        if (tools == null || !gameplayCamera) return;
        var motion = tools[(int)tool];
        if (!motion.Renderer) return;

        var transform = motion.Renderer.transform;
        var bounds = motion.Renderer.bounds;
        var right = gameplayCamera.transform.right;
        var viewport = gameplayCamera.WorldToViewportPoint(bounds.center);
        bool exitLeft = viewport.x < 0.5f;
        viewport.x = exitLeft ? 0f : 1f;
        float margin = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z))) + 0.35f;
        float distance = Vector3.Dot(gameplayCamera.ViewportToWorldPoint(viewport) - bounds.center, right);
        distance += exitLeft ? -margin : margin;
        var worldShift = right * distance;
        var localShift = transform.parent ? transform.parent.InverseTransformVector(worldShift) : worldShift;
        motion.From = transform.localPosition;
        motion.Away = motion.From + localShift;
        motion.Elapsed = 0f;
        motion.Playing = true;
    }

    public void PlayMiss()
    {
        if (tools == null) return;
        int candidateCount = 0;
        int selected = -1;
        for (int i = 0; i < tools.Length; i++)
        {
            if (!tools[i].Renderer || !tools[i].Renderer.gameObject.activeInHierarchy) continue;
            if (Random.Range(0, ++candidateCount) == 0) selected = i;
        }
        if (selected >= 0) PlayTool((Tool)selected);

        missSprites.Clear();
        foreach (var tool in tools)
            if (tool.Renderer) missSprites.Add(tool.Renderer);
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var tooth in root.GetComponentsInChildren<ToothDecay>())
                missSprites.Add(tooth.GetComponent<SpriteRenderer>());
        missElapsed = 0f;
    }

    public void ResetFeedback()
    {
        ClearMissEffects();
        missElapsed = MissTime;
        missSprites.Clear();
        if (tools == null) return;
        foreach (var motion in tools)
        {
            if (motion.Renderer && motion.Playing) motion.Renderer.transform.localPosition = motion.Rest;
            motion.Playing = false;
        }
    }

    private void OnDisable() => ResetFeedback();

    private void Update() => ClearMissEffects();

    private void LateUpdate()
    {
        if (!AudioListener.pause) Advance(Time.deltaTime);
    }

    private void Advance(float deltaTime)
    {
        if (deltaTime <= 0f) return;
        foreach (var motion in tools)
            if (motion.Playing && motion.Renderer) MoveTool(motion, deltaTime);

        if (missElapsed >= MissTime) return;
        float phase = missElapsed / MissTime;
        missElapsed += deltaTime;
        if (gameplayCamera)
        {
            var basis = gameplayCamera.transform;
            cameraOffset = (basis.right * Mathf.Sin(phase * 31f) +
                basis.up * (0.45f * Mathf.Sin(phase * 43f))) * (ShakeDistance * (1f - phase));
            basis.position += cameraOffset;
        }

        float flashStrength = Mathf.Sin(phase * Mathf.PI) * 0.42f;
        if (flashStrength <= 0f) return;
        foreach (var renderer in missSprites)
        {
            if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            var original = renderer.color;
            var red = new Color(1f, 0.13f, 0.13f, original.a);
            var tint = new Tint
            {
                Renderer = renderer,
                Warp = renderer.GetComponent<SpriteWarpRig>(),
                Original = original,
                Applied = Color.Lerp(original, red, flashStrength)
            };
            renderer.color = tint.Applied;
            if (tint.Warp) tint.Warp.Refresh();
            appliedTints.Add(tint);
        }
    }

    private void ClearMissEffects()
    {
        if (gameplayCamera && cameraOffset != Vector3.zero)
            gameplayCamera.transform.position -= cameraOffset;
        cameraOffset = Vector3.zero;

        foreach (var tint in appliedTints)
        {
            if (!tint.Renderer || tint.Renderer.color != tint.Applied) continue;
            tint.Renderer.color = tint.Original;
            if (tint.Warp) tint.Warp.Refresh();
        }
        appliedTints.Clear();
    }

    private static ToolMotion CreateMotion(SpriteRenderer renderer) =>
        new ToolMotion { Renderer = renderer, Rest = renderer ? renderer.transform.localPosition : Vector3.zero };

    private static void MoveTool(ToolMotion motion, float delta)
    {
        motion.Elapsed += delta;
        float elapsed = motion.Elapsed;
        if (elapsed < ExitTime)
            motion.Renderer.transform.localPosition = Vector3.Lerp(motion.From, motion.Away, Mathf.SmoothStep(0f, 1f, elapsed / ExitTime));
        else if (elapsed < ExitTime + AwayTime)
            motion.Renderer.transform.localPosition = motion.Away;
        else
        {
            float time = Mathf.Clamp01((elapsed - ExitTime - AwayTime) / ReturnTime);
            motion.Renderer.transform.localPosition = Vector3.Lerp(motion.Away, motion.Rest, Mathf.SmoothStep(0f, 1f, time));
            motion.Playing = time < 1f;
        }
    }
}
