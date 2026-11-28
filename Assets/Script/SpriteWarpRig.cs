using System.Collections.Generic;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
[AddComponentMenu("2D/2D Warp Rig")]
public sealed class SpriteWarpRig : MonoBehaviour
{
    public const int CageSize = 4;
    private const int GridSize = 19;
    public const int MaxCageSize = 12;
    [SerializeField, HideInInspector] private int columns = CageSize;
    [SerializeField, HideInInspector] private int rows = CageSize;
    public int Columns => columns;
    public int Rows => rows;
    public int PointCount => columns * rows;

    [SerializeField, Range(-1f, 1f)] private float weight;
    [SerializeField, HideInInspector] private Vector2[] negativePose = new Vector2[CageSize * CageSize];
    [SerializeField, HideInInspector] private Vector2[] positivePose = new Vector2[CageSize * CageSize];

    [System.Serializable]
    private struct KeyedCage
    {
        public Vector2 point00;
        public Vector2 point01;
        public Vector2 point02;
        public Vector2 point03;
        public Vector2 point04;
        public Vector2 point05;
        public Vector2 point06;
        public Vector2 point07;
        public Vector2 point08;
        public Vector2 point09;
        public Vector2 point10;
        public Vector2 point11;
        public Vector2 point12;
        public Vector2 point13;
        public Vector2 point14;
        public Vector2 point15;

        public Vector2 GetOffset(int index) => index switch
        {
            0 => point00,
            1 => point01,
            2 => point02,
            3 => point03,
            4 => point04,
            5 => point05,
            6 => point06,
            7 => point07,
            8 => point08,
            9 => point09,
            10 => point10,
            11 => point11,
            12 => point12,
            13 => point13,
            14 => point14,
            15 => point15,
            _ => throw new System.ArgumentOutOfRangeException(nameof(index))
        };
    }

    [SerializeField, HideInInspector] private KeyedCage keyedCage;
    public const int PoseBankSize = 4096;

    [System.Serializable]
    public sealed class CagePose
    {
        public int columns = CageSize;
        public int rows = CageSize;
        public Vector2[] points;

        public CagePose(int columns = CageSize, int rows = CageSize)
        {
            this.columns = columns;
            this.rows = rows;
            points = new Vector2[columns * rows];
        }

        public Vector2 Sample(Vector2 uv) => SamplePose(points,
            columns >= 2 ? columns : CageSize, rows >= 2 ? rows : CageSize, uv);
    }

    [System.Serializable]
    public sealed class PoseBank
    {
        public List<CagePose> poses = new List<CagePose>();
    }

    [SerializeField, HideInInspector] private float warpPose;
    [SerializeField, HideInInspector] private List<PoseBank> poseBanks = new List<PoseBank>();

    public List<PoseBank> PoseBanks => poseBanks;

    private Vector2[] combinedPose;
    private readonly Vector2[] legacyOffsets = new Vector2[CageSize * CageSize];

    private SpriteRenderer source;
    private SpriteSkin skin;
    [SerializeField] private SpriteMask linkedMask;
    private SpriteMask mask;
    private SpriteMask warpedMask;
    private SpriteMask hiddenMask;
    private Sprite maskSprite;
    private Texture2D maskTexture;
    private RenderTexture maskTarget;
    private CommandBuffer maskCommands;
    private const int MaskResolution = 512;
    private MeshRenderer output;
    private Mesh mesh;
    private MaterialPropertyBlock properties;
    private Vector3[] vertices;
    private readonly Vector2[] gridOffsets = new Vector2[GridSize * GridSize];
    private Color32[] colors;
    private Sprite meshSprite;
    private bool hidingSource;
    private Color32 lastTint;

    private void OnEnable()
    {
        source = GetComponent<SpriteRenderer>();
        skin = GetComponent<SpriteSkin>();
        mask = GetComponent<SpriteMask>();
        Refresh();
    }

    private void LateUpdate() => Refresh();
    private void OnDidApplyAnimationProperties() => Refresh();

    private void OnDisable()
    {
        ShowSource();
        ReleaseMask();
        if (output)
        {
            output.enabled = false;
            Release(output.gameObject);
        }
        if (mesh) Release(mesh);
        output = null;
        mesh = null;
        meshSprite = null;
    }

    public string GetSetupIssue()
    {
        if (!source || !source.sprite)
            return "Assign a Sprite to the Sprite Renderer.";
        if (source.sprite.packed || source.drawMode != SpriteDrawMode.Simple)
            return "Use an unpacked Sprite with Draw Mode set to Simple.";
        if (!source.sharedMaterial || source.sharedMaterial.shader.name != "Sprites/Default")
            return "Use the Sprites/Default shader.";
        if (source.maskInteraction != SpriteMaskInteraction.None || (mask && mask.enabled))
            return "Choose a piece outside the eye masking setup, such as the mouth.";
        if (linkedMask && (linkedMask.sprite != source.sprite || source.flipX || source.flipY))
            return "Link a Sprite Mask using the same Sprite, with Flip X and Flip Y turned off.";
        if (skin && skin.enabled && !TryGetSpriteMatrix(out _))
            return "Choose a Sprite bound to one bone, or a Sprite without Sprite Skin.";
        return null;
    }

    public Vector2 GetOffset(int index, bool positive) =>
        (positive ? positivePose : negativePose)[index];

    public void SetOffset(int index, bool positive, Vector2 offset) =>
        (positive ? positivePose : negativePose)[index] = offset;

    public void ResizeCage(int newColumns, int newRows)
    {
        newColumns = Mathf.Clamp(newColumns, 2, MaxCageSize);
        newRows = Mathf.Clamp(newRows, 2, MaxCageSize);
        if (newColumns == columns && newRows == rows) return;
        negativePose = ResampleCage(negativePose, newColumns, newRows);
        positivePose = ResampleCage(positivePose, newColumns, newRows);
        columns = newColumns;
        rows = newRows;
        Refresh();
    }

    private Vector2[] ResampleCage(Vector2[] pose, int newColumns, int newRows)
    {
        var result = new Vector2[newColumns * newRows];
        for (int i = 0; i < result.Length; i++)
            result[i] = SamplePose(pose, columns, rows, CageUV(i, newColumns, newRows));
        return result;
    }

    public Vector2 GetAnimatedOffset(int index) =>
        GetBaseAnimatedOffset(index) + EvaluatePose(warpPose, index);

    public Vector2 GetBaseAnimatedOffset(int index)
    {
        if (columns == CageSize && rows == CageSize)
            return keyedCage.GetOffset(index) + GetPoseContribution(index);

        for (int i = 0; i < legacyOffsets.Length; i++) legacyOffsets[i] = keyedCage.GetOffset(i);
        return SamplePose(legacyOffsets, CageSize, CageSize, CageUV(index, columns, rows)) +
            GetPoseContribution(index);
    }

    public Vector2 EvaluatePose(float value, int point)
    {
        int bankIndex = Mathf.FloorToInt(value / PoseBankSize) - 1;
        if (bankIndex < 0 || bankIndex >= poseBanks.Count)
            return Vector2.zero;

        var poses = poseBanks[bankIndex].poses;
        if (poses.Count == 0) return Vector2.zero;

        float position = Mathf.Clamp(value % PoseBankSize, 0f, poses.Count - 1);
        int first = Mathf.FloorToInt(position);
        int second = Mathf.Min(first + 1, poses.Count - 1);
        var uv = CageUV(point, columns, rows);
        return Vector2.LerpUnclamped(poses[first].Sample(uv), poses[second].Sample(uv), position - first);
    }

    public Vector2 GetPoseContribution(int index) =>
        GetOffset(index, weight >= 0f) * Mathf.Clamp01(Mathf.Abs(weight));

    public Vector2 GetRestPoint(int index)
    {
        var uv = CageUV(index, columns, rows);
        return ToSpritePoint(source.sprite, uv);
    }

    public bool TryGetWorldMatrix(out Matrix4x4 matrix)
    {
        if (!TryGetSpriteMatrix(out var spriteMatrix))
        {
            matrix = Matrix4x4.identity;
            return false;
        }

        matrix = transform.localToWorldMatrix * spriteMatrix;
        return true;
    }

    public void Refresh()
    {
        if (!isActiveAndEnabled || GetSetupIssue() != null || !source.enabled ||
            (source.forceRenderingOff && !hidingSource) || !TryGetSpriteMatrix(out var spriteMatrix))
        {
            if (output) output.enabled = false;
            ShowSource();
            return;
        }

        if (combinedPose == null || combinedPose.Length != PointCount) combinedPose = new Vector2[PointCount];
        bool hasDeformation = false;
        for (int i = 0; i < combinedPose.Length; i++)
        {
            combinedPose[i] = GetAnimatedOffset(i);
            hasDeformation |= combinedPose[i] != Vector2.zero;
        }
        if (!hasDeformation)
        {
            if (output) output.enabled = false;
            ShowSource();
            return;
        }

        if (!output) CreateOutput();
        var sprite = source.sprite;
        if (meshSprite != sprite) BuildGrid(sprite);

        var step = sprite.rect.size / (sprite.pixelsPerUnit * (GridSize - 1f));
        for (int i = 0; i < gridOffsets.Length; i++)
            gridOffsets[i] = SamplePose(combinedPose, columns, rows, GridUV(i));

        // Keep the eye stencil and the visible mesh on the same, consistently wound grid.
        float amount = linkedMask ? FindUnfoldedAmount(step) : 1f;
        for (int i = 0; i < vertices.Length; i++)
        {
            var point = ToSpritePoint(sprite, GridUV(i)) + gridOffsets[i] * amount;
            vertices[i] = spriteMatrix.MultiplyPoint3x4(point);
        }

        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        Color32 tint = source.color;
        if (!lastTint.Equals(tint))
        {
            for (int i = 0; i < colors.Length; i++) colors[i] = tint;
            mesh.colors32 = colors;
            lastTint = tint;
        }

        output.sharedMaterial = source.sharedMaterial;
        output.sortingLayerID = source.sortingLayerID;
        output.sortingOrder = source.sortingOrder;
        output.gameObject.layer = gameObject.layer;
        source.GetPropertyBlock(properties);
        properties.SetTexture("_MainTex", sprite.texture);
        properties.SetVector("_Flip", Vector4.one);
        properties.SetColor("_RendererColor", Color.white);
        output.SetPropertyBlock(properties);
        RefreshMask();
        output.enabled = true;
        source.forceRenderingOff = true;
        hidingSource = true;
    }

    private bool TryGetSpriteMatrix(out Matrix4x4 matrix)
    {
        matrix = Matrix4x4.identity;
        if (!source || !source.sprite) return false;

        if (skin && skin.enabled)
        {
            var bones = skin.boneTransforms;
            var bindPoses = source.sprite.GetBindPoses();
            if (bindPoses.Length != 1 || bones == null || bones.Length != 1 || !bones[0])
                return false;
            matrix = transform.worldToLocalMatrix * bones[0].localToWorldMatrix * bindPoses[0];
        }

        matrix = Matrix4x4.Scale(new Vector3(source.flipX ? -1f : 1f, source.flipY ? -1f : 1f, 1f)) * matrix;
        return true;
    }

    private void ShowSource()
    {
        if (source && hidingSource) source.forceRenderingOff = false;
        hidingSource = false;
        if (warpedMask) warpedMask.enabled = false;
        if (hiddenMask) hiddenMask.forceRenderingOff = false;
        hiddenMask = null;
    }

    private void RefreshMask()
    {
        if (hiddenMask && hiddenMask != linkedMask)
        {
            hiddenMask.forceRenderingOff = false;
            hiddenMask = null;
        }
        if (!linkedMask || !linkedMask.enabled || !linkedMask.gameObject.activeInHierarchy ||
            (linkedMask.forceRenderingOff && !hiddenMask))
        {
            ReleaseMask();
            return;
        }

        if (!warpedMask)
        {
            var preview = new GameObject("Warped Sprite Mask", typeof(SpriteMask));
            preview.hideFlags = HideFlags.HideAndDontSave;
            preview.transform.SetParent(transform, false);
            warpedMask = preview.GetComponent<SpriteMask>();
            var format = GraphicsFormat.R8G8B8A8_UNorm;
            maskTarget = new RenderTexture(MaskResolution, MaskResolution, 0, format)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            maskTexture = new Texture2D(MaskResolution, MaskResolution, format, TextureCreationFlags.None)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            maskSprite = Sprite.Create(maskTexture, new Rect(0, 0, MaskResolution, MaskResolution),
                new Vector2(0.5f, 0.5f), MaskResolution, 0, SpriteMeshType.FullRect);
            maskSprite.hideFlags = HideFlags.HideAndDontSave;
            warpedMask.sprite = maskSprite;
            maskCommands = new CommandBuffer { name = "Rasterize Warp Mask" };
        }

        // Render the visible mesh into a rectangular alpha mask with the same UVs and triangles.
        var bounds = mesh.bounds;
        var padding = Vector2.Max((Vector2)bounds.size / (MaskResolution - 2f), Vector2.one * 0.00001f);
        var min = (Vector2)bounds.min - padding;
        var max = (Vector2)bounds.max + padding;
        var size = max - min;
        warpedMask.transform.localPosition = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z);
        warpedMask.transform.localScale = new Vector3(size.x, size.y, 1f);

        maskCommands.Clear();
        maskCommands.SetRenderTarget(maskTarget);
        maskCommands.ClearRenderTarget(false, true, Color.clear);
        var projection = Matrix4x4.Ortho(min.x, max.x, min.y, max.y, -100f, 100f);
        maskCommands.SetViewProjectionMatrices(Matrix4x4.identity, projection);
        maskCommands.DrawMesh(mesh, Matrix4x4.identity, source.sharedMaterial, 0, 0, properties);
        bool canCopy = (SystemInfo.copyTextureSupport & CopyTextureSupport.RTToTexture) != 0;
        if (canCopy) maskCommands.CopyTexture(maskTarget, maskTexture);
        Graphics.ExecuteCommandBuffer(maskCommands);
        if (!canCopy)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = maskTarget;
            maskTexture.ReadPixels(new Rect(0, 0, MaskResolution, MaskResolution), 0, 0, false);
            maskTexture.Apply(false);
            RenderTexture.active = previous;
        }

        warpedMask.sharedMaterial = linkedMask.sharedMaterial;
        warpedMask.alphaCutoff = linkedMask.alphaCutoff;
        warpedMask.isCustomRangeActive = linkedMask.isCustomRangeActive;
        warpedMask.frontSortingLayerID = linkedMask.frontSortingLayerID;
        warpedMask.frontSortingOrder = linkedMask.frontSortingOrder;
        warpedMask.backSortingLayerID = linkedMask.backSortingLayerID;
        warpedMask.backSortingOrder = linkedMask.backSortingOrder;
        warpedMask.spriteSortPoint = linkedMask.spriteSortPoint;
        warpedMask.gameObject.layer = linkedMask.gameObject.layer;
        warpedMask.enabled = true;
        linkedMask.forceRenderingOff = true;
        hiddenMask = linkedMask;
    }

    private float FindUnfoldedAmount(Vector2 step)
    {
        if (HasUnfoldedGrid(step, 1f)) return 1f;

        float low = 0f;
        float high = 1f;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) * 0.5f;
            if (HasUnfoldedGrid(step, middle)) low = middle;
            else high = middle;
        }
        return low;
    }

    private bool HasUnfoldedGrid(Vector2 step, float amount)
    {
        float minimumArea = step.x * step.y * 0.04f;
        var horizontal = new Vector2(step.x, 0f);
        var vertical = new Vector2(0f, step.y);
        for (int y = 0; y < GridSize - 1; y++)
        {
            for (int x = 0; x < GridSize - 1; x++)
            {
                int i = y * GridSize + x;
                var bottom = horizontal + (gridOffsets[i + 1] - gridOffsets[i]) * amount;
                var left = vertical + (gridOffsets[i + GridSize] - gridOffsets[i]) * amount;
                var top = horizontal + (gridOffsets[i + GridSize + 1] - gridOffsets[i + GridSize]) * amount;
                var right = vertical + (gridOffsets[i + GridSize + 1] - gridOffsets[i + 1]) * amount;
                if (Cross(bottom, left) < minimumArea || Cross(top, right) < minimumArea)
                    return false;
            }
        }
        return true;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static Vector2 GridUV(int index) =>
        new Vector2(index % GridSize, index / GridSize) / (GridSize - 1f);

    private void ReleaseMask()
    {
        if (hiddenMask) hiddenMask.forceRenderingOff = false;
        hiddenMask = null;
        if (warpedMask)
        {
            warpedMask.enabled = false;
            Release(warpedMask.gameObject);
        }
        if (maskSprite) Release(maskSprite);
        if (maskTexture) Release(maskTexture);
        if (maskTarget) Release(maskTarget);
        maskCommands?.Release();
        warpedMask = null;
        maskSprite = null;
        maskTexture = null;
        maskTarget = null;
        maskCommands = null;
    }

    private void CreateOutput()
    {
        var preview = new GameObject("Warp Mesh", typeof(MeshFilter), typeof(MeshRenderer));
        preview.hideFlags = HideFlags.HideAndDontSave;
        preview.transform.SetParent(transform, false);
        output = preview.GetComponent<MeshRenderer>();
        output.shadowCastingMode = ShadowCastingMode.Off;
        output.receiveShadows = false;
        mesh = new Mesh { name = "Sprite Warp", hideFlags = HideFlags.HideAndDontSave };
        mesh.MarkDynamic();
        preview.GetComponent<MeshFilter>().sharedMesh = mesh;
        properties = new MaterialPropertyBlock();
    }

    private void BuildGrid(Sprite sprite)
    {
        mesh.Clear();
        vertices = new Vector3[GridSize * GridSize];
        colors = new Color32[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[(GridSize - 1) * (GridSize - 1) * 6];
        var rect = sprite.rect;
        var textureSize = new Vector2(sprite.texture.width, sprite.texture.height);

        int triangle = 0;
        for (int y = 0; y < GridSize; y++)
        {
            for (int x = 0; x < GridSize; x++)
            {
                int index = y * GridSize + x;
                var uv = new Vector2(x, y) / (GridSize - 1f);
                uvs[index] = (rect.position + uv * rect.size) / textureSize;
                colors[index] = source.color;
                if (x == GridSize - 1 || y == GridSize - 1) continue;
                triangles[triangle++] = index;
                triangles[triangle++] = index + GridSize;
                triangles[triangle++] = index + 1;
                triangles[triangle++] = index + 1;
                triangles[triangle++] = index + GridSize;
                triangles[triangle++] = index + GridSize + 1;
            }
        }

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.colors32 = colors;
        mesh.triangles = triangles;
        lastTint = source.color;
        meshSprite = sprite;
    }

    private static Vector2 ToSpritePoint(Sprite sprite, Vector2 uv) =>
        (sprite.rect.size * uv - sprite.pivot) / sprite.pixelsPerUnit;

    private static Vector2 CageUV(int index, int width, int height) =>
        new Vector2((index % width) / (width - 1f), (index / width) / (height - 1f));

    private static Vector2 SamplePose(Vector2[] pose, int width, int height, Vector2 uv)
    {
        var cell = uv * new Vector2(width - 1f, height - 1f);
        int x = Mathf.Min((int)cell.x, width - 2);
        int y = Mathf.Min((int)cell.y, height - 2);
        float tx = cell.x - x;
        return Spline(
            SampleRow(pose, width, x, Mathf.Max(0, y - 1), tx),
            SampleRow(pose, width, x, y, tx),
            SampleRow(pose, width, x, y + 1, tx),
            SampleRow(pose, width, x, Mathf.Min(height - 1, y + 2), tx),
            cell.y - y);
    }

    private static Vector2 SampleRow(Vector2[] pose, int width, int x, int y, float t)
    {
        int row = y * width;
        return Spline(pose[row + Mathf.Max(0, x - 1)], pose[row + x],
            pose[row + x + 1], pose[row + Mathf.Min(width - 1, x + 2)], t);
    }

    private static Vector2 Spline(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));

    private static void Release(Object target)
    {
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
