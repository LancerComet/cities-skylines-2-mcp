using System;
using System.Collections.Generic;
using System.Globalization;

namespace CS2MCP
{
    internal static class GridPlanValidation
    {
        internal static bool TryFloatList(string raw, out List<float> values)
        {
            values = new List<float>();
            foreach (string part in raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!float.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || float.IsNaN(value) || float.IsInfinity(value)) return false;
                values.Add(value);
            }
            return true;
        }

        internal static List<float> Axis(float min, float max, float step)
        {
            var values = new List<float>();
            if (float.IsNaN(min) || float.IsInfinity(min) || float.IsNaN(max) || float.IsInfinity(max)
                || float.IsNaN(step) || float.IsInfinity(step) || step < 8f || max < min) return values;
            // Bound allocation before the caller checks the 200-line limit. Double
            // arithmetic also avoids a float increment stalling at large coordinates.
            for (int i = 0; i <= 200; i++)
            {
                double value = (double)min + (double)i * step;
                if (value > (double)max + 0.001) break;
                values.Add((float)Math.Round(value, 2));
            }
            return values;
        }
    }
}
