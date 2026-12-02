using UnityEngine;

// Vienos dalies cilindras: įsimena pradinę pozą ir seka du inkarus.
// Nereikia žinoti mesh ašies ar pivot vietos.
// Starto metu cilindras ir abu inkarai turi būti teisingoje (poilsio) pozicijoje.
[DefaultExecutionOrder(150)]
public class StretchCylinder : MonoBehaviour
{
    public Transform anchorBase;   // fiksuotas galas
    public Transform anchorEnd;    // judantis galas
    [Range(0.3f, 1f)] public float minStretch = 0.6f;
    [Range(1f, 3f)] public float maxStretch = 1.6f;

    Vector3 restDir, restOffset, baseScale;
    Quaternion restRotation;
    float restLength;
    int axis;
    bool ready;

    void Awake() { Capture(); }

    public void Capture()
    {
        if (!anchorBase || !anchorEnd) return;
        Vector3 d = anchorEnd.position - anchorBase.position;
        restLength = d.magnitude;
        if (restLength < 0.0001f) return;
        restDir = d / restLength;
        restRotation = transform.rotation;
        restOffset = transform.position - anchorBase.position;
        baseScale = transform.localScale;

        // Kuri lokali ašis sutampa su linija tarp inkarų?
        Vector3 local = Quaternion.Inverse(restRotation) * restDir;
        axis = Mathf.Abs(local.x) > Mathf.Abs(local.y)
            ? (Mathf.Abs(local.x) > Mathf.Abs(local.z) ? 0 : 2)
            : (Mathf.Abs(local.y) > Mathf.Abs(local.z) ? 1 : 2);
        ready = true;
    }

    void LateUpdate() { Align(); }

    public void Align()
    {
        if (!ready || !anchorBase || !anchorEnd) return;
        Vector3 d = anchorEnd.position - anchorBase.position;
        float length = d.magnitude;
        if (length < 0.0001f) return;
        Vector3 dir = d / length;

        Quaternion delta = Quaternion.FromToRotation(restDir, dir);
        float stretch = Mathf.Clamp(length / restLength, minStretch, maxStretch);

        // Pozicijos poslinkį išilgai linijos taip pat ištempiame, kad mesh lieka prigludęs prie inkarų.
        Vector3 along = restDir * Vector3.Dot(restOffset, restDir);
        Vector3 across = restOffset - along;
        Vector3 offset = delta * (across + along * stretch);

        transform.SetPositionAndRotation(anchorBase.position + offset, delta * restRotation);

        var s = baseScale;
        s[axis] *= stretch;
        transform.localScale = s;
    }

    void OnDrawGizmosSelected()
    {
        if (!anchorBase || !anchorEnd) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(anchorBase.position, anchorEnd.position);
    }
}