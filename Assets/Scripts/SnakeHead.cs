using UnityEngine;

internal static class SnakeHead
{
    public const float Clearance = 0.21f;

    public static Material BodyMaterial => Resources.Load<Material>("Snake/Striped Snake Body");

    public static Transform Create(Transform parent)
    {
        var model = Resources.Load<GameObject>("Snake/Gliding Head");
        var head = Object.Instantiate(model, parent, false);
        head.name = "Gliding Snake Head";
        head.GetComponentInChildren<MeshRenderer>().sharedMaterial =
            Resources.Load<Material>("Snake/Gliding Head Skin");
        return head.transform;
    }
}
