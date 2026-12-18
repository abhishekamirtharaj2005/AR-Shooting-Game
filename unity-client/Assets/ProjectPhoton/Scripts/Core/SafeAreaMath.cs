using System;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Normalized anchor rectangle in [0, 1] viewport space.
    /// </summary>
    public readonly struct NormalizedRect
    {
        public float MinX { get; }
        public float MinY { get; }
        public float MaxX { get; }
        public float MaxY { get; }

        public NormalizedRect(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }
    }

    /// <summary>
    /// Pure-C# calculations for mobile safe-area anchors across notch and display-cutout aspect ratios.
    /// </summary>
    public static class SafeAreaMath
    {
        public static NormalizedRect ComputeNormalizedAnchors(
            float safeX,
            float safeY,
            float safeWidth,
            float safeHeight,
            int screenWidth,
            int screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0)
            {
                return new NormalizedRect(0f, 0f, 1f, 1f);
            }

            float minX = Clamp01(safeX / screenWidth);
            float minY = Clamp01(safeY / screenHeight);
            float maxX = Clamp01((safeX + safeWidth) / screenWidth);
            float maxY = Clamp01((safeY + safeHeight) / screenHeight);

            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;

            return new NormalizedRect(minX, minY, maxX, maxY);
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
