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

        /// <summary>A four-cornered face, turned so its front looks the way given.</summary>
        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 uv)
        {
            if (LooksAway(a, b, c, outward)) Quad(d, c, b, a, uv);
            else Quad(a, b, c, d, uv);
        }

        /// <summary>A triangle, turned so its front looks the way given.</summary>
        public void Facing(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector2 uv)
        {
            if (LooksAway(a, b, c, outward)) Triangle(c, b, a, uv);
            else Triangle(a, b, c, uv);
        }

        /// <summary>A box stretched between two points, a width across and a depth the other way.</summary>
        public void Beam(Vector3 from, Vector3 to, float width, float depth, Vector2 uv)
        {
            Vector3 along = (to - from).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, along);
            // A beam standing straight up has no level direction of its own.
            across = across.sqrMagnitude < 0.001f ? Vector3.right : across.normalized;
            Vector3 over = Vector3.Cross(along, across);
            Vector3 x = across * (width * 0.5f);
            Vector3 y = over * (depth * 0.5f);

            Vector3 a = -x - y;
            Vector3 b = x - y;
            Vector3 c = x + y;
            Vector3 d = -x + y;
            Face(from + a, from + b, to + b, to + a, a + b, uv);
            Face(from + b, from + c, to + c, to + b, b + c, uv);
            Face(from + c, from + d, to + d, to + c, c + d, uv);
            Face(from + d, from + a, to + a, to + d, d + a, uv);
            Face(from + a, from + b, from + c, from + d, -along, uv);
            Face(to + a, to + b, to + c, to + d, along, uv);
        }

        // A face wound clockwise seen from its front has its front along this cross product.
        static bool LooksAway(Vector3 a, Vector3 b, Vector3 c, Vector3 outward) => Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;

        /// <summary>Whether no face has been added yet.</summary>
        public bool IsEmpty => vertices.Count == 0;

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
