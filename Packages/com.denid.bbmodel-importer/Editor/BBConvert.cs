using UnityEngine;

namespace Denid.BBModel
{
    // Blockbench space: right-handed, Y-up, units in pixels.
    // Unity space: left-handed, Y-up, units in meters.
    // Conversion mirrors the X axis and scales by 1/pixelsPerUnit.
    // Because of the mirror, rotations about Y and Z flip sign; X stays.
    // Blockbench Euler angles are degrees applied in three.js order 'ZYX'
    // (X applied first, then Y, then Z).
    public static class BBConvert
    {
        public static Vector3 ConvertPosition(Vector3 bb, float pixelsPerUnit)
        {
            return new Vector3(-bb.x, bb.y, bb.z) / pixelsPerUnit;
        }

        // Converts a Blockbench ZYX Euler rotation (degrees) into a Unity quaternion.
        public static Quaternion ConvertRotation(Vector3 eulerDeg)
        {
            return Quaternion.AngleAxis(-eulerDeg.z, Vector3.forward)
                 * Quaternion.AngleAxis(-eulerDeg.y, Vector3.up)
                 * Quaternion.AngleAxis(eulerDeg.x, Vector3.right);
        }

        // The same conversion computed by conjugating the Blockbench (three.js,
        // right-handed) rotation matrix with the X-mirror. Used to validate
        // ConvertRotation and by the tests.
        public static Quaternion ConvertRotationViaMatrix(Vector3 eulerDeg)
        {
            Matrix4x4 bb = BBRotationMatrix(eulerDeg);
            // Conjugate by S = diag(-1,1,1): R'[i,j] = s_i * R[i,j] * s_j
            for (int i = 0; i < 3; i++)
            {
                bb[0, i] = -bb[0, i];
                bb[i, 0] = -bb[i, 0];
            }
            // Extract quaternion from the resulting basis columns.
            Vector3 up = bb.GetColumn(1);
            Vector3 fwd = bb.GetColumn(2);
            return Quaternion.LookRotation(fwd, up);
        }

        // Standard right-handed rotation matrices (Rodrigues), composed in
        // three.js 'ZYX' order: R = Rz * Ry * Rx (X applied first).
        public static Matrix4x4 BBRotationMatrix(Vector3 eulerDeg)
        {
            float x = eulerDeg.x * Mathf.Deg2Rad;
            float y = eulerDeg.y * Mathf.Deg2Rad;
            float z = eulerDeg.z * Mathf.Deg2Rad;
            float cx = Mathf.Cos(x), sx = Mathf.Sin(x);
            float cy = Mathf.Cos(y), sy = Mathf.Sin(y);
            float cz = Mathf.Cos(z), sz = Mathf.Sin(z);

            Matrix4x4 rx = Matrix4x4.identity;
            rx[1, 1] = cx; rx[1, 2] = -sx;
            rx[2, 1] = sx; rx[2, 2] = cx;

            Matrix4x4 ry = Matrix4x4.identity;
            ry[0, 0] = cy; ry[0, 2] = sy;
            ry[2, 0] = -sy; ry[2, 2] = cy;

            Matrix4x4 rz = Matrix4x4.identity;
            rz[0, 0] = cz; rz[0, 1] = -sz;
            rz[1, 0] = sz; rz[1, 1] = cz;

            return rz * ry * rx;
        }

        public static Vector2 ConvertUV(float x, float y, float w, float h)
        {
            if (w <= 0) w = 1;
            if (h <= 0) h = 1;
            return new Vector2(x / w, 1f - y / h);
        }
    }
}
