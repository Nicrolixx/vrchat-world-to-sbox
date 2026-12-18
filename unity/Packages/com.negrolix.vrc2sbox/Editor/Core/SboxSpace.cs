using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Conversions Unity (Y up, left-handed, meters) -> s&amp;box (Z up, right-handed, inches).
    /// Formulas from the SPEC §1 contract: this is the ONLY class implementing them on the Unity side.
    /// </summary>
    public static class SboxSpace
    {
        public const float METER = 39.3701f;

        /// <summary>Position: sbox = (u.z, -u.x, u.y) * METER</summary>
        public static Vector3 Pos(Vector3 u)
        {
            return new Vector3(u.z, -u.x, u.y) * METER;
        }

        /// <summary>Direction / normal (no scaling): sbox = (u.z, -u.x, u.y)</summary>
        public static Vector3 Dir(Vector3 u)
        {
            return new Vector3(u.z, -u.x, u.y);
        }

        /// <summary>Rotation: sbox = (-u.z, u.x, -u.y, u.w). Returned as a Vector4 (x,y,z,w).</summary>
        public static Vector4 Rot(Quaternion u)
        {
            return new Vector4(-u.z, u.x, -u.y, u.w);
        }

        /// <summary>Local scale: sbox = (u.z, u.x, u.y) (permutation, no sign change).</summary>
        public static Vector3 Scale(Vector3 u)
        {
            return new Vector3(u.z, u.x, u.y);
        }

        /// <summary>Scalar length (radius, distance, height...) in inches.</summary>
        public static float Length(float meters)
        {
            return meters * METER;
        }

        /// <summary>Box size (magnitudes): permutation + conversion to inches.</summary>
        public static Vector3 Size(Vector3 u)
        {
            return Scale(u) * METER;
        }

        /// <summary>UV: v' = 1 - v</summary>
        public static Vector2 Uv(Vector2 uv)
        {
            return new Vector2(uv.x, 1f - uv.y);
        }

        /// <summary>Inverse position: u = (-s.y, s.z, s.x) / METER</summary>
        public static Vector3 UnityPos(Vector3 s)
        {
            return new Vector3(-s.y, s.z, s.x) / METER;
        }

        /// <summary>Inverse rotation: u = (s.y, -s.z, -s.x, s.w)</summary>
        public static Quaternion UnityRot(Vector4 s)
        {
            return new Quaternion(s.y, -s.z, -s.x, s.w);
        }

        /// <summary>Axis of a Unity capsule (0=X,1=Y,2=Z) expressed as an s&amp;box axis.</summary>
        public static string CapsuleAxis(int unityDirection)
        {
            switch (unityDirection)
            {
                case 0: return "Y"; // X Unity -> -Y s&box
                case 2: return "X"; // Z Unity -> X s&box
                default: return "Z"; // Y Unity -> Z s&box
            }
        }

        public static float[] Arr(Vector3 v)
        {
            return new[] { v.x, v.y, v.z };
        }

        public static float[] Arr(Vector4 v)
        {
            return new[] { v.x, v.y, v.z, v.w };
        }
    }
}
