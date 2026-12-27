using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Collects flat-shaded faces into one mesh. No corner is shared between two faces, so
    /// each face keeps its own normal and its own colour from the palette atlas.
    /// Faces are wound clockwise seen from their front.
    /// A face may carry four more numbers for its material: the same at each of its corners,
    /// or a note of its own for each corner.
    /// </summary>
    sealed class LowPolyMeshBuilder
    {
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uvs = new();
        // Made with the first face that has something to say: most meshes never need it.
        List<Vector4> notes;

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uv) => Triangle(a, b, c, uv, default);

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uv, Vector4 note) => Triangle(a, b, c, uv, note, note, note);

        /// <summary>A face whose corners each carry their own note, in the order of the corners.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uv, Vector4 noteA, Vector4 noteB, Vector4 noteC)
        {
            if (notes == null && (noteA != default || noteB != default || noteC != default))
            {
                notes = new List<Vector4>(vertices.Count + 3);
                for (int vertex = 0; vertex < vertices.Count; vertex++) notes.Add(default);
            }

            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            uvs.Add(uv);
            uvs.Add(uv);
            uvs.Add(uv);
            if (notes == null) return;

            notes.Add(noteA);
            notes.Add(noteB);
            notes.Add(noteC);
        }

        /// <summary>A four-cornered face, its corners given in order around it.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv) => Quad(a, b, c, d, uv, default);

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv, Vector4 note)
        {
            Triangle(a, b, c, uv, note);
            Triangle(a, c, d, uv, note);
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
            if (notes != null) mesh.SetUVs(1, notes);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
