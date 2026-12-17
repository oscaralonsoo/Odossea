using UnityEngine;

// Draws the ropes of a MassBalance, from each platform up to its pulley. Separate from
// MassBalance because that one is disabled on the online client, and the ropes must follow
// the platforms there too.
public class BalanceRopes : MonoBehaviour
{
    [SerializeField] Transform leftPlatform;
    [SerializeField] Transform rightPlatform;
    [SerializeField] Transform leftPulley;
    [SerializeField] Transform rightPulley;
    [SerializeField] LineRenderer leftRope;
    [SerializeField] LineRenderer rightRope;
    [SerializeField] LineRenderer topRope;
    [SerializeField] float platformHalfHeight = 0.5f;

    void LateUpdate()
    {
        Set(leftRope, leftPlatform, leftPulley);
        Set(rightRope, rightPlatform, rightPulley);
        if (topRope != null && leftPulley != null && rightPulley != null)
        {
            topRope.positionCount = 2;
            topRope.SetPosition(0, leftPulley.position);
            topRope.SetPosition(1, rightPulley.position);
        }
    }

    void Set(LineRenderer rope, Transform platform, Transform pulley)
    {
        if (rope == null || platform == null || pulley == null) return;
        rope.positionCount = 2;
        rope.SetPosition(0, platform.position + Vector3.up * platformHalfHeight);
        rope.SetPosition(1, pulley.position);
    }
}
