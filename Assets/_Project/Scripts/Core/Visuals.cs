using System.Collections.Generic;
using UnityEngine;


public static class Visuals
{
    static Material baseMaterial;
    static readonly Dictionary<Color, Material> cache = new Dictionary<Color, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        baseMaterial = null;
        cache.Clear();
    }

    public static void SetBaseMaterial(Material m)
    {
        if (m == null || m == baseMaterial) return;
        baseMaterial = m;
        cache.Clear();
    }

    public static Material Mat(Color color)
    {
        if (cache.TryGetValue(color, out var m) && m != null) return m;
        if (baseMaterial == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseMaterial = tmp.GetComponent<Renderer>().sharedMaterial;
            Object.Destroy(tmp);
        }
        m = new Material(baseMaterial) { color = color };
        cache[color] = m;
        return m;
    }

    public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color color, bool castShadows = true)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = Mat(color);
        if (!castShadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    public static void Beam(Vector3 from, Vector3 to, Color color, float width, float life)
    {
        var dir = to - from;
        float len = dir.magnitude;
        if (len < 0.01f) return;
        var go = Prim(PrimitiveType.Cube, null, (from + to) * 0.5f, new Vector3(width, width, len), color, false);
        go.transform.rotation = Quaternion.LookRotation(dir);
        Object.Destroy(go, life);
    }
}
