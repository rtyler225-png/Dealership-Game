using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// A side-view picture of the car for the car card, drawn in its paint color (ported from the Gemini Edition's
/// CarSideViewCanvas). Sedans are three-box, hatchbacks have a sloped rear, pickups a cab and a bed. Placeholder
/// until real car art exists; the nose points right.
/// </summary>
public partial class CarSideView : Control
{
    private static readonly Color Backdrop = new(0.11f, 0.14f, 0.18f);
    private static readonly Color FloorBand = new(0.18f, 0.21f, 0.26f);
    private static readonly Color FloorLine = new(0.35f, 0.40f, 0.48f);
    private static readonly Color Glass = new(0.18f, 0.26f, 0.36f);
    private static readonly Color Chrome = new(0.82f, 0.84f, 0.86f);
    private static readonly Color Tire = new(0.08f, 0.09f, 0.11f);
    private static readonly Color Hub = new(0.75f, 0.78f, 0.82f);

    private string _body = "sedan";
    private Color _paint = Colors.Crimson;
    private bool _isTowTruck;

    public CarSideView()
    {
        CustomMinimumSize = new Vector2(300, 92);
        MouseFilter = MouseFilterEnum.Pass; // the wheel still scrolls the page it sits on
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TooltipText = "Double-click to see it on the lot";
    }

    public void Show(string bodyType, Color paint, bool isTowTruck = false)
    {
        if (bodyType == _body && paint == _paint && isTowTruck == _isTowTruck)
        {
            return;
        }

        _body = bodyType;
        _paint = paint;
        _isTowTruck = isTowTruck;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        var backdrop = new StyleBoxFlat { BgColor = Backdrop };
        backdrop.SetCornerRadiusAll(4);
        DrawStyleBox(backdrop, new Rect2(0, 0, w, h));
        DrawRect(new Rect2(0, h * 0.74f, w, h * 0.26f - 1), FloorBand);
        DrawLine(new Vector2(0, h * 0.74f), new Vector2(w, h * 0.74f), FloorLine, 1.5f);

        float left = w * 0.16f, right = w * 0.84f, span = right - left;
        float baseY = h * 0.70f;
        var trim = _paint.Darkened(0.45f);
        Vector2 At(float along, float up) => new(left + span * along, baseY - up);

        switch (_body)
        {
            case "pickup":
                DrawRect(new Rect2(left, baseY - 22, span, 22), _paint);
                DrawRect(new Rect2(left, baseY - 22, span, 22), trim, filled: false, width: 1.5f);
                DrawColoredPolygon([At(0.44f, 22), At(0.47f, 41), At(0.72f, 41), At(0.78f, 22)], _paint);
                DrawColoredPolygon([At(0.49f, 25), At(0.51f, 37), At(0.70f, 37), At(0.75f, 25)], Glass);
                DrawLine(At(0.02f, 23), At(0.42f, 23), trim, 2f); // bed rail
                if (_isTowTruck)
                {
                    var steel = new Color(0.76f, 0.80f, 0.85f);
                    var amber = new Color(1f, 0.68f, 0.08f);
                    // Wrecker boom over bed + drop sling + amber cab warning bar.
                    DrawLine(At(0.34f, 22), At(0.03f, 44), steel, 3.2f);
                    DrawLine(At(0.22f, 22), At(0.14f, 36), steel, 2.2f);
                    DrawLine(At(0.03f, 44), At(0.03f, 26), amber, 2f);
                    DrawRect(new Rect2(At(0.54f, 45), new Vector2(span * 0.12f, 4)), amber);
                }
                break;
            case "hatchback":
                DrawRect(new Rect2(left, baseY - 19, span, 19), _paint);
                DrawRect(new Rect2(left, baseY - 19, span, 19), trim, filled: false, width: 1.5f);
                DrawColoredPolygon([At(0.02f, 19), At(0.10f, 36), At(0.62f, 37), At(0.78f, 19)], _paint);
                DrawColoredPolygon([At(0.08f, 21), At(0.14f, 33), At(0.60f, 34), At(0.72f, 21)], Glass);
                DrawLine(At(0.40f, 21), At(0.40f, 34), _paint, 2.5f); // door pillar
                break;
            default:
                DrawRect(new Rect2(left, baseY - 20, span, 20), _paint);
                DrawRect(new Rect2(left, baseY - 20, span, 20), trim, filled: false, width: 1.5f);
                DrawColoredPolygon([At(0.20f, 20), At(0.28f, 37), At(0.66f, 37), At(0.75f, 20)], _paint);
                DrawColoredPolygon([At(0.25f, 22), At(0.31f, 34), At(0.64f, 34), At(0.70f, 22)], Glass);
                DrawLine(At(0.47f, 22), At(0.47f, 34), _paint, 2.5f); // door pillar
                break;
        }

        // Chrome bumpers, lights and a trim line, the way 1985 cars wore them.
        DrawRect(new Rect2(left - 5, baseY - 9, 7, 6), Chrome);
        DrawRect(new Rect2(right - 2, baseY - 9, 7, 6), Chrome);
        DrawRect(new Rect2(right - 4, baseY - 17, 4, 6), new Color(1f, 0.96f, 0.72f));
        DrawRect(new Rect2(left, baseY - 17, 4, 6), new Color(0.88f, 0.16f, 0.16f));
        DrawLine(new Vector2(left + 6, baseY - 12), new Vector2(right - 6, baseY - 12), _paint.Lightened(0.25f), 1f);

        foreach (float along in new[] { 0.20f, 0.80f })
        {
            var wheel = new Vector2(left + span * along, baseY);
            DrawCircle(wheel, 12, Tire);
            DrawCircle(wheel, 6.5f, Hub);
            DrawCircle(wheel, 2.5f, new Color(0.35f, 0.38f, 0.42f));
        }
    }
}
