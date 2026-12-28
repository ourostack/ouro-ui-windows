namespace OuroShop.Walk;

internal static class Bounds
{
    internal static bool Usable(double x, double y, double width, double height, bool offscreen) =>
        !offscreen && double.IsFinite(x) && double.IsFinite(y) &&
        double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0 &&
        double.IsFinite(x + width) && double.IsFinite(y + height);
}
