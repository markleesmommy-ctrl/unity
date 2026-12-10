using NamoProject;
using UnityEngine;

public class MouseParallax2D : MonoBehaviour
{
    public float moveAmount = 0.4f; // ระยะขยับสูงสุดจากจุดเริ่มต้น (ค่าน้อย = ขยับนิดเดียว)
    public float smoothSpeed = 5f;  // ความนุ่มตอนขยับตามเมาส์

    private Vector3 startPos;

    void Start()
    {
        startPos = transform.position;
    }

    void Update()
    {
        Vector2 cursorPos = CursorInputService.Instance != null
            ? CursorInputService.Instance.ScreenPosition
            : (Vector2)Input.mousePosition;

        // แปลงตำแหน่งเมาส์เป็นสัดส่วน -1 ถึง 1 เทียบกับกลางหน้าจอ
        float normX = Mathf.Clamp((cursorPos.x / Mathf.Max(1f, Screen.width)) * 2f - 1f, -1f, 1f);
        float normY = Mathf.Clamp((cursorPos.y / Mathf.Max(1f, Screen.height)) * 2f - 1f, -1f, 1f);

        // เมาส์ขยับไปทางไหน ให้ BG ขยับไปทางตรงข้ามเล็กน้อย (ถ้าอยากให้ไปทางเดียวกับเมาส์ ให้ลบเครื่องหมาย - หน้า normX และ normY)
        Vector3 targetPos = startPos + new Vector3(-normX * moveAmount, -normY * moveAmount, 0f);

        transform.position = Vector3.Lerp(transform.position, targetPos, smoothSpeed * Time.deltaTime);
    }
}