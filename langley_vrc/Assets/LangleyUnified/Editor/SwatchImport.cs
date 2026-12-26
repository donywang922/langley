using System;
using System.Collections.Generic;
using UnityEngine;

namespace Langley.Unified.Editor
{
    // m19: UV2 is free after Surface has been packed into UV3. Leave FBX geometry intact.
    internal static class SwatchImport
    {
        const int Count = 80;
        const float Pitch = 2 * Mathf.PI / Count;

        public static void Encode(Mesh mesh)
        {
            var v = mesh.vertices;
            var data = new Vector2[v.Length];
            if (mesh.subMeshCount == 1)
            {
                // A chip is narrower than its slot, including the bevels. Each vertex
                // on a chip must get exactly the same slot and original lift.
                var high = new float[Count];
                var slot = new int[v.Length];
                float up = Mathf.Sign(mesh.bounds.center.z);
                for (int i = 0; i < v.Length; i++)
                {
                    float phase = Mathf.Atan2(v[i].y,v[i].x) / Pitch;
                    int id = Mathf.RoundToInt(phase);
                    if (Mathf.Abs(phase-id) > .4f) throw new Exception("Swatch straddles a slot boundary");
                    slot[i] = (id + Count) % Count;
                    high[slot[i]] = Mathf.Max(high[slot[i]], up * v[i].z);
                }
                int peak = Array.IndexOf(high, Mathf.Max(high));
                float low = Mathf.Min(high);
                if (low < .028f || Mathf.Abs(high[peak]-.0389f) > .0001f)
                    throw new Exception("Unexpected m19 card spacing or height. Check local axes.");
                int ramp = high[(peak+1)%Count] > high[(peak+Count-1)%Count] ? 1 : -1;
                for (int i = 0; i < v.Length; i++)
                    data[i] = new Vector2(((slot[i]-peak)*ramp+Count)%Count, up*(high[slot[i]]-low));
                Debug.Log($"Swatch cam: up={up} ramp={ramp} peak={peak} lift={high[peak]-low:F6}");
            }
            else
            {
                // Label and scalloped carrier are joined; the fixed bottom plate,
                // axle and ramp are disconnected islands. Reconnect UV/normal splits
                // only for classification, never weld or modify a mesh vertex.
                var parent = new int[v.Length];
                int Root(int i) {
                    while (i != parent[i]) { parent[i] = parent[parent[i]]; i = parent[i]; }
                    return i;
                }
                var first = new Dictionary<Vector3,int>();
                for (int i = 0; i < v.Length; i++)
                {
                    if (!first.TryGetValue(v[i],out int j)) first[v[i]] = j = i;
                    parent[i] = j;
                }
                var tri = mesh.triangles;
                for (int i = 0; i < tri.Length; i+=3)
                {
                    int r = Root(tri[i]);
                    parent[Root(tri[i+1])] = r;
                    parent[Root(tri[i+2])] = r;
                }
                var rotating = new HashSet<int>();
                for (int i = 0; i < v.Length; i++)
                    if (Mathf.Abs(v[i].z) > .0245f || v[i].x*v[i].x+v[i].y*v[i].y > .066f*.066f)
                        rotating.Add(Root(i));
                int moving = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    bool turn = rotating.Contains(Root(i));
                    data[i] = new Vector2(turn ? -1 : -2, 0);
                    if (turn) moving++;
                }
                if (moving==0 || moving==v.Length) throw new Exception("Swatch base classification failed");
                Debug.Log($"Swatch carrier: {moving}/{v.Length} vertices");
            }
            mesh.uv3 = data;
        }
    }
}
