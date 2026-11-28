using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
public sealed class BloodSurfaceEffect : MaskableGraphic
{
    private const int WaveSegments = 18;
    private const int BubbleCount = 10;
    private const int BubbleSegments = 12;
    private static readonly Color32 SurfaceColor = new Color32(255, 140, 145, 255);
    private static readonly Color32 BubbleColor = new Color32(101, 2, 32, 255);
    private static readonly Color32 DeepRed = new Color32(87, 0, 23, 235);
    private static readonly Vector2 WhiteUV = new Vector2(0.5f, 0.5f);

    [SerializeField] private Image fill;
    private float phase;

    private float paintedFill = -1f;

    private void LateUpdate()
    {
        if (Application.isPlaying && !AudioListener.pause)
        {
            phase = Mathf.Repeat(phase + Time.deltaTime, 20000f);
            SetVerticesDirty();
        }
        else if (fill != null && !Mathf.Approximately(paintedFill, fill.fillAmount))
            SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (fill == null || !fill.enabled)
            return;

        paintedFill = fill.fillAmount;
        Rect bounds = rectTransform.rect;
        float height = bounds.height * fill.fillAmount;
        float surface = bounds.yMin + height;
        if (bounds.width <= 2f || height <= 26f)
            return;

        DrawSurface(mesh, bounds, surface);
        for (int i = 0; i < BubbleCount; i++)
        {
            float travel = Mathf.Repeat(i * 0.618f + phase * (0.15f + 0.012f * (i % 4)), 1f);
            float column = 0.26f + 0.48f * Mathf.Repeat(i * 0.382f, 1f);
            float sway = Mathf.Sin(phase * 2f + i * 1.7f) * 0.045f;
            float radius = bounds.width * (0.105f + 0.025f * (i % 4));
            var center = new Vector2(bounds.xMin + bounds.width * (column + sway),
                Mathf.Lerp(bounds.yMin + radius, surface - radius - 23f, travel));
            Color32 tint = BubbleColor;
            tint.a = (byte)(tint.a * Mathf.Clamp01(Mathf.Min(travel, 1f - travel) * 9f));
            DrawBubble(mesh, center, radius, tint);
            Color32 shine = SurfaceColor;
            shine.a = tint.a;
            DrawBubble(mesh, center + new Vector2(-0.6f, 0.75f), radius * 0.79f, shine);
        }
    }

    private void DrawSurface(VertexHelper mesh, Rect bounds, float surface)
    {
        for (int i = 0; i <= WaveSegments; i++)
        {
            float t = (float)i / WaveSegments;
            float x = Mathf.Lerp(bounds.xMin, bounds.xMax, t);
            float y = surface - 8f + 7f * Mathf.Sin(t * Mathf.PI * 2f - phase * 4f);
            mesh.AddVert(new Vector3(x, y), SurfaceColor, WhiteUV);
            mesh.AddVert(new Vector3(x, y - 13f), DeepRed, WhiteUV);
            if (i == 0)
                continue;

            int index = 2 * i;
            mesh.AddTriangle(index - 2, index, index - 1);
            mesh.AddTriangle(index - 1, index, index + 1);
        }
    }

    private static void DrawBubble(VertexHelper mesh, Vector2 center, float radius, Color32 tint)
    {
        int first = mesh.currentVertCount;
        for (int i = 0; i <= BubbleSegments; i++)
        {
            float angle = (float)i / BubbleSegments * Mathf.PI * 2f;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            mesh.AddVert(center + direction * radius, tint, WhiteUV);
            mesh.AddVert(center + direction * radius * 0.64f, tint, WhiteUV);
            if (i == 0)
                continue;

            int index = first + i * 2;
            mesh.AddTriangle(index - 2, index - 1, index);
            mesh.AddTriangle(index - 1, index + 1, index);
        }
    }
}
