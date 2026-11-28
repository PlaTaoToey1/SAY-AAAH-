using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;
using UnityEngine.Rendering;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
[AddComponentMenu("2D/2D Warp Rig")]
public sealed class SpriteWarpRig : MonoBehaviour
{
    public const int CageSize = 4;
    private const int GridSize = 19;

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
        public Vector2[] points = new Vector2[CageSize * CageSize];
    }

    [System.Serializable]
    public sealed class PoseBank
    {
        public List<CagePose> poses = new List<CagePose>();
    }

    [SerializeField, HideInInspector] private float warpPose;
    [SerializeField, HideInInspector] private List<PoseBank> poseBanks = new List<PoseBank>();

    public List<PoseBank> PoseBanks => poseBanks;

    private readonly Vector2[] combinedPose = new Vector2[CageSize * CageSize];

    private SpriteRenderer source;
    private SpriteSkin skin;
    [SerializeField] private SpriteMask linkedMask;
    private SpriteMask mask;
    private SpriteMask warpedMask;
    private SpriteMask hiddenMask;
    private Sprite maskSprite;
    private Vector2[] maskPoints;
    private Vector2[] maskUV;
    private ushort[] maskTriangles;
    private MeshRenderer output;
    private Mesh mesh;
    private MaterialPropertyBlock properties;
    private Vector3[] vertices;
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

    public Vector2 GetAnimatedOffset(int index) =>
        GetBaseAnimatedOffset(index) + EvaluatePose(warpPose, index);

    public Vector2 GetBaseAnimatedOffset(int index) =>
        keyedCage.GetOffset(index) + GetPoseContribution(index);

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
        return Vector2.LerpUnclamped(poses[first].points[point], poses[second].points[point], position - first);
    }

    public Vector2 GetPoseContribution(int index) =>
        GetOffset(index, weight >= 0f) * Mathf.Clamp01(Mathf.Abs(weight));

    public Vector2 GetRestPoint(int index)
    {
        var uv = new Vector2(index % CageSize, index / CageSize) / (CageSize - 1f);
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

        for (int y = 0; y < GridSize; y++)
        {
            for (int x = 0; x < GridSize; x++)
            {
                var uv = new Vector2(x, y) / (GridSize - 1f);
                var point = ToSpritePoint(sprite, uv) + SamplePose(combinedPose, uv);
                vertices[y * GridSize + x] = spriteMatrix.MultiplyPoint3x4(point);
            }
        }

        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        RefreshMask(sprite);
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

    private void RefreshMask(Sprite sprite)
    {
        if (hiddenMask && hiddenMask != linkedMask)
        {
            hiddenMask.forceRenderingOff = false;
            hiddenMask = null;
        }
        if (!linkedMask || !linkedMask.enabled || !linkedMask.gameObject.activeInHierarchy || (linkedMask.forceRenderingOff && !hiddenMask))
        {
            ReleaseMask();
            return;
        }
        if (!warpedMask || warpedMask.transform.parent != linkedMask.transform ||
            maskSprite.texture != sprite.texture || maskSprite.rect != sprite.rect || maskSprite.pivot != sprite.pivot)
        {
            ReleaseMask();
            var preview = new GameObject("Warped Sprite Mask", typeof(SpriteMask));
            preview.hideFlags = HideFlags.HideAndDontSave;
            preview.transform.SetParent(linkedMask.transform, false);
            warpedMask = preview.GetComponent<SpriteMask>();
            maskSprite = Sprite.Create(sprite.texture, sprite.rect, sprite.pivot / sprite.rect.size,
                sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            maskSprite.hideFlags = HideFlags.HideAndDontSave;
            maskPoints = new Vector2[GridSize * GridSize];
            maskTriangles = System.Array.ConvertAll(mesh.GetTriangles(0), index => (ushort)index);
            for (int i = 0; i < maskPoints.Length; i++)
                maskPoints[i] = GridUV(i) * sprite.rect.size;
            maskSprite.OverrideGeometry(maskPoints, maskTriangles);
            maskUV = maskSprite.uv;
        }

        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < maskPoints.Length; i++)
        {
            var uv = GridUV(i);
            maskPoints[i] = uv * sprite.rect.size + SamplePose(combinedPose, uv) * sprite.pixelsPerUnit;
            min = Vector2.Min(min, maskPoints[i]);
            max = Vector2.Max(max, maskPoints[i]);
        }
        var shift = (min + max - sprite.rect.size) * 0.5f;
        for (int i = 0; i < maskPoints.Length; i++)
            maskPoints[i] -= shift;

        warpedMask.transform.localPosition = shift / sprite.pixelsPerUnit;
        maskSprite.OverrideGeometry(maskPoints, maskTriangles);
        using (var uvs = new NativeArray<Vector2>(maskUV, Allocator.Temp))
            maskSprite.SetVertexAttribute(VertexAttribute.TexCoord0, uvs);

        warpedMask.sprite = maskSprite;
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
        warpedMask = null;
        maskSprite = null;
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

    private static Vector2 SamplePose(Vector2[] pose, Vector2 uv)
    {
        var cell = uv * (CageSize - 1);
        int x = Mathf.Min((int)cell.x, CageSize - 2);
        int y = Mathf.Min((int)cell.y, CageSize - 2);
        float tx = cell.x - x;
        return Spline(
            SampleRow(pose, x, Mathf.Max(0, y - 1), tx),
            SampleRow(pose, x, y, tx),
            SampleRow(pose, x, y + 1, tx),
            SampleRow(pose, x, Mathf.Min(CageSize - 1, y + 2), tx),
            cell.y - y);
    }

    private static Vector2 SampleRow(Vector2[] pose, int x, int y, float t)
    {
        int row = y * CageSize;
        return Spline(pose[row + Mathf.Max(0, x - 1)], pose[row + x],
            pose[row + x + 1], pose[row + Mathf.Min(CageSize - 1, x + 2)], t);
    }

    private static Vector2 Spline(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));

    private static void Release(Object target)
    {
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
