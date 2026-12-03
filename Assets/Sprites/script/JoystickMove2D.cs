using UnityEngine;

public class JoystickMove2D : MonoBehaviour
{
    public float moveSpeed = 5f;

    void Update()
    {
        Vector3 mouseWorldPos = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        mouseWorldPos.z = transform.position.z;

        Vector2 direction = (Vector2)(mouseWorldPos - transform.position);

        if (direction.magnitude > 0.1f)
        {
            direction.Normalize();
            transform.Translate(direction * moveSpeed * Time.deltaTime);
        }
    }
}