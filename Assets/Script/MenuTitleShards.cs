using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MenuTitleShards : MaskableGraphic
{
    private struct Shard
    {
        public UIVertex A;
        public UIVertex B;
        public UIVertex C;
        public Vector3 Center;
        public Vector3 Velocity;
        public float Spin;
    }

    private readonly List<Shard> shards = new List<Shard>();
    private float age;
    private float opacity = 1f;

    public override Texture mainTexture => material.mainTexture;

    public static void BreakApart(TMP_Text label, Vector2 impact, List<MenuTitleShards> output)
    {
        label.ForceMeshUpdate();
        TMP_TextInfo text = label.textInfo;
        int materialCount = text.materialCount;
        var graphics = new MenuTitleShards[materialCount];
        Vector3 origin = label.rectTransform.InverseTransformPoint(label.rectTransform.parent.TransformPoint(impact));

        for (int i = 0; i < text.characterCount; i++)
        {
            TMP_CharacterInfo character = text.characterInfo[i];
            if (!character.isVisible)
                continue;

            int index = character.materialReferenceIndex;
            TMP_MeshInfo mesh = text.meshInfo[index];
            if (graphics[index] == null)
            {
                var fragmentRoot = new GameObject("Title Shards", typeof(RectTransform), typeof(MenuTitleShards));
                fragmentRoot.layer = label.gameObject.layer;
                var rect = (RectTransform)fragmentRoot.transform;
                rect.SetParent(label.rectTransform, false);
                rect.anchorMin = label.rectTransform.pivot;
                rect.anchorMax = label.rectTransform.pivot;
                rect.anchoredPosition = Vector2.zero;

                MenuTitleShards graphic = fragmentRoot.GetComponent<MenuTitleShards>();
                graphic.material = mesh.material != null ? mesh.material : label.fontSharedMaterial;
                graphic.raycastTarget = false;
                graphics[index] = graphic;
                output.Add(graphic);
            }
            graphics[index].AddGlyph(mesh, character.vertexIndex, origin);
        }

        label.rectTransform.SetAsLastSibling();
        label.enabled = false;
    }

    private void AddGlyph(TMP_MeshInfo mesh, int index, Vector3 origin)
    {
        UIVertex bottomLeft = ReadVertex(mesh, index);
        UIVertex topRight = ReadVertex(mesh, index + 2);
        UIVertex center = bottomLeft;
        center.position = (bottomLeft.position + topRight.position) * 0.5f;
        center.uv0 = (bottomLeft.uv0 + topRight.uv0) * 0.5f;

        for (int edge = 0; edge < 4; edge++)
        {
            UIVertex a = ReadVertex(mesh, index + edge);
            UIVertex b = ReadVertex(mesh, index + (edge + 1) % 4);
            Vector3 midpoint = (a.position + b.position + center.position) / 3f;
            Vector2 outward = ((Vector2)(midpoint - origin)).normalized;
            Vector2 velocity = outward * Random.Range(480f, 920f) + Random.insideUnitCircle * 280f;
            shards.Add(new Shard
            {
                A = a,
                B = b,
                C = center,
                Center = midpoint,
                Velocity = velocity,
                Spin = Random.Range(-520f, 520f)
            });
        }
    }

    private static UIVertex ReadVertex(TMP_MeshInfo mesh, int index)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = mesh.vertices[index];
        vertex.uv0 = mesh.uvs0[index];
        vertex.uv1 = mesh.uvs2[index];
        vertex.color = mesh.colors32[index];
        return vertex;
    }

    public void Animate(float elapsed, float alpha)
    {
        age = elapsed;
        opacity = alpha;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        foreach (Shard shard in shards)
        {
            Quaternion turn = Quaternion.Euler(0f, 0f, age * shard.Spin);
            Vector3 position = shard.Center + shard.Velocity * age + Vector3.down * (age * age * 620f);
            int start = mesh.currentVertCount;
            mesh.AddVert(MoveVertex(shard.A, shard.Center, position, turn));
            mesh.AddVert(MoveVertex(shard.B, shard.Center, position, turn));
            mesh.AddVert(MoveVertex(shard.C, shard.Center, position, turn));
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }

    private UIVertex MoveVertex(UIVertex vertex, Vector3 center, Vector3 position, Quaternion turn)
    {
        vertex.position = position + turn * (vertex.position - center);
        Color32 tint = vertex.color;
        tint.a = (byte)(tint.a * opacity);
        vertex.color = tint;
        return vertex;
    }
}
