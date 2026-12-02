#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class StretchCylinderTools
{
    // Pažymėk cilindrą, tada Ctrl paspaudus pažymėk ir du kaulus: pirma fiksuotą, paskui judantį.
    // Paprasčiau: pažymėk TIKTAI cilindrą, o kaulus priskirk vėliau ranka.
    [MenuItem("Tools/Excavator/Create cylinder anchors")]
    static void Create()
    {
        foreach (var go in Selection.gameObjects)
        {
            var filter = go.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) continue;

            var b = filter.sharedMesh.bounds;
            int axis = b.size.x > b.size.y ? (b.size.x > b.size.z ? 0 : 2) : (b.size.y > b.size.z ? 1 : 2);
            Vector3 dir = Vector3.zero; dir[axis] = 1;
            Vector3 aLocal = b.center - dir * b.extents[axis];
            Vector3 bLocal = b.center + dir * b.extents[axis];

            var cyl = go.GetComponent<StretchCylinder>();
            if (!cyl) cyl = Undo.AddComponent<StretchCylinder>(go);

            // Inkarus laikinai dedame po cilindro tėvu; vėliau perkelk po atitinkamais kaulais (Keep world position).
            var parent = go.transform.parent;
            cyl.anchorBase = Anchor(go.name + "_AnchorBase", parent, go.transform.TransformPoint(aLocal));
            cyl.anchorEnd = Anchor(go.name + "_AnchorEnd", parent, go.transform.TransformPoint(bLocal));
            EditorUtility.SetDirty(cyl);
        }
    }

    static Transform Anchor(string name, Transform parent, Vector3 world)
    {
        var a = new GameObject(name).transform;
        Undo.RegisterCreatedObjectUndo(a.gameObject, "Create anchor");
        a.SetParent(parent, false);
        a.position = world;
        return a;
    }
}
#endif