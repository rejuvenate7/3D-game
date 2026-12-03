using UnityEngine;

public class OrbitCamera : MonoBehaviour
{
    public Transform target;
    public float orbitSpeed = 8f;
    public float distance = 35f;
    public float height = 25f;

    private float angle;

    private void LateUpdate()
    {
        if (target == null)
            return;

        angle += orbitSpeed * Time.deltaTime;

        Vector3 offset = Quaternion.Euler(0f, angle, 0f)
            * new Vector3(0f, height, -distance);

        transform.position = target.position + offset;
        transform.LookAt(target);
    }
}