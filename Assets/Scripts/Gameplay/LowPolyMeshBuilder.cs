using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Collects flat-shaded faces into one mesh. No corner is shared between two faces, so
    /// each face keeps its own normal and its own colour from the palette atlas.
    /// Faces are wound clockwise seen from their front.
    /// </summary>
    sealed class LowPolyMeshBuilder
    {
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uvs = new();

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uv)
        {
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            uvs.Add(uv);
            uvs.Add(uv);
            uvs.Add(uv);
        }

        /// <summary>A four-cornered face, its corners given in order around it.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv)
        {
            Triangle(a, b, c, uv);
            Triangle(a, c, d, uv);
        }

        public Mesh ToMesh(string name)
        {
            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;

            var mesh = new Mesh
            {
                name = name,
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
