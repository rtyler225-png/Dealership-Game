using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// The top-down car drawing (ported from the Gemini Edition): drop shadow, painted body, glass, a lighter
/// roof panel, headlights and taillights. Shared by cars on the lot and passing traffic.
/// </summary>
public static class CarArt
{
    private static readonly Color Shadow = new(0, 0, 0, 0.28f);
    private static readonly Color Glass = new(0.14f, 0.20f, 0.28f, 0.92f);
    private static readonly Color Bed = new(0.18f, 0.19f, 0.21f);
    private static readonly Color HeadLight = new(1f, 0.96f, 0.78f);
    private static readonly Color TailLight = new(0.88f, 0.16f, 0.16f);
    private static readonly Color SelectedOutline = new(1f, 0.85f, 0.3f);
    private static readonly Color TowAmber = new(1f, 0.68f, 0.08f);
    private static readonly Color TowSteel = new(0.76f, 0.80f, 0.85f);

    /// <param name="heading">Radians, 0 = facing north (up), clockwise; the sim's convention.</param>
    /// <param name="bodyType">"sedan", "hatchback" or "pickup".</param>
    public static void Draw(CanvasItem canvas, Vector2 center, float heading, float lengthPx, float widthPx, Color paint, string bodyType, bool selected, bool isTowTruck = false)
    {
        // Local space: +X is the nose.
        canvas.DrawSetTransform(center, heading - MathF.PI / 2, Vector2.One);
        float halfL = lengthPx / 2, halfW = widthPx / 2;

        canvas.DrawRect(new Rect2(-halfL + 3, -halfW + 3, lengthPx, widthPx), Shadow);
        if (selected)
        {
            canvas.DrawRect(new Rect2(-halfL - 4, -halfW - 4, lengthPx + 8, widthPx + 8), SelectedOutline, filled: false, width: 2.5f);
        }

        var body = new Rect2(-halfL, -halfW, lengthPx, widthPx);
        canvas.DrawRect(body, paint);
        canvas.DrawRect(body, paint.Darkened(0.45f), filled: false, width: 1.5f);

        switch (bodyType)
        {
            case "pickup":
                canvas.DrawRect(new Rect2(-halfL + 4, -halfW + 4, lengthPx * 0.42f, widthPx - 8), Bed);
                if (isTowTruck)
                {
                    // Flatbed rails, twin A-frame tow boom, rear hazard bumper, and amber cab lightbar.
                    canvas.DrawRect(new Rect2(-halfL + 3, -halfW + 3, lengthPx * 0.45f, widthPx - 6), TowSteel, filled: false, width: 1.5f);
                    var pivot = new Vector2(-halfL + 18, 0);
                    canvas.DrawLine(new Vector2(-halfL + 4, -halfW + 7), pivot, TowSteel, 2.2f);
                    canvas.DrawLine(new Vector2(-halfL + 4, halfW - 7), pivot, TowSteel, 2.2f);
                    canvas.DrawLine(pivot, new Vector2(-halfL - 4, 0), TowAmber, 2.5f);
                    canvas.DrawRect(new Rect2(-halfL - 1, -halfW + 3, 3, widthPx - 6), TowAmber);
                }
                canvas.DrawRect(new Rect2(halfL * 0.05f, -halfW + 4, lengthPx * 0.16f, widthPx - 8), Glass);
                canvas.DrawRect(new Rect2(-halfL * 0.08f, -halfW + 5, lengthPx * 0.18f, widthPx - 10), paint.Lightened(0.12f));
                if (isTowTruck)
                {
                    canvas.DrawRect(new Rect2(-halfL * 0.02f, -halfW + 6, 4.5f, widthPx - 12), TowAmber);
                }
                break;
            case "hatchback":
                canvas.DrawRect(new Rect2(-halfL * 0.75f, -halfW + 4, lengthPx * 0.62f, widthPx - 8), Glass);
                canvas.DrawRect(new Rect2(-halfL * 0.55f, -halfW + 6, lengthPx * 0.36f, widthPx - 12), paint.Lightened(0.14f));
                break;
            default:
                canvas.DrawRect(new Rect2(-halfL * 0.58f, -halfW + 4, lengthPx * 0.56f, widthPx - 8), Glass);
                canvas.DrawRect(new Rect2(-halfL * 0.34f, -halfW + 6, lengthPx * 0.32f, widthPx - 12), paint.Lightened(0.12f));
                break;
        }

        canvas.DrawRect(new Rect2(halfL - 3, -halfW + 3, 3, 6), HeadLight);
        canvas.DrawRect(new Rect2(halfL - 3, halfW - 9, 3, 6), HeadLight);
        canvas.DrawRect(new Rect2(-halfL, -halfW + 3, 3, 6), TailLight);
        canvas.DrawRect(new Rect2(-halfL, halfW - 9, 3, 6), TailLight);

        canvas.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
