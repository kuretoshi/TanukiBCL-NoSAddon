using System;

namespace TanukiBCL.Roles;

internal static class HeroColorPickerGeometry
{
    internal const float Radius = 2.1f, BrightnessHeight = 2.6f;
    // Same hue orientation, 64 hue steps and 24 radial steps as NebulaPlayerTab.
    internal static (byte hue, byte distance) FromPoint(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y)) return (0,0);
        int distance = (int)Math.Clamp(Math.Sqrt((double)x*x+(double)y*y)/Radius*24,0,23);
        int hue = (int)(Math.Atan2(-x,y)/(Math.PI*2)*64);
        hue = (hue%64+64)%64;
        return ((byte)hue,(byte)distance);
    }
    internal static (float x, float y) ToPoint(byte hue, byte distance)
    {
        double angle = (hue%64)/64d*Math.PI*2+Math.PI*.5;
        float radius = Math.Min((int)distance,23)/24f*Radius;
        return ((float)Math.Cos(angle)*radius,(float)Math.Sin(angle)*radius);
    }
    internal static float Brightness(float y) => float.IsFinite(y) ? Math.Clamp((y+BrightnessHeight*.5f)/BrightnessHeight,0,1) : 1;
    internal static float Diameter(float width, float height) => Math.Max(.9f,Math.Min(width*.75f,height-1.85f));
}
