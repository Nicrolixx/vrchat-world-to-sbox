namespace UnityEngine
{
	public enum Space { World = 0, Self = 1 }
	public enum ForceMode { Force = 0, Acceleration = 5, Impulse = 1, VelocityChange = 2 }
	public enum ForceMode2D { Force = 0, Impulse = 1 }
	public enum SendMessageOptions { RequireReceiver = 0, DontRequireReceiver = 1 }
	public enum QueryTriggerInteraction { UseGlobal = 0, Ignore = 1, Collide = 2 }
	public enum PrimitiveType { Sphere = 0, Capsule = 1, Cylinder = 2, Cube = 3, Plane = 4, Quad = 5 }
	public enum LightType { Spot = 0, Directional = 1, Point = 2, Area = 3, Rectangle = 3, Disc = 4 }
	public enum LightShadows { None = 0, Hard = 1, Soft = 2 }
	public enum RigidbodyInterpolation { None = 0, Interpolate = 1, Extrapolate = 2 }
	public enum CollisionDetectionMode { Discrete = 0, Continuous = 1, ContinuousDynamic = 2, ContinuousSpeculative = 3 }
	[System.Flags]
	public enum RigidbodyConstraints
	{
		None = 0, FreezePositionX = 2, FreezePositionY = 4, FreezePositionZ = 8, FreezeRotationX = 16, FreezeRotationY = 32,
		FreezeRotationZ = 64, FreezePosition = 14, FreezeRotation = 112, FreezeAll = 126
	}
	public enum AudioRolloffMode { Logarithmic = 0, Linear = 1, Custom = 2 }
	public enum FFTWindow { Rectangular, Triangle, Hamming, Hanning, Blackman, BlackmanHarris }
	public enum RuntimePlatform
	{
		OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7, IPhonePlayer = 8, Android = 11, LinuxPlayer = 13, LinuxEditor = 16
	}
	public enum CursorLockMode { None = 0, Locked = 1, Confined = 2 }
	public enum WrapMode { Once = 1, Loop = 2, PingPong = 4, Default = 0, ClampForever = 8, Clamp = 1 }
	public enum FilterMode { Point = 0, Bilinear = 1, Trilinear = 2 }
	public enum TextureWrapMode { Repeat = 0, Clamp = 1, Mirror = 2, MirrorOnce = 3 }
	public enum TextureFormat { Alpha8 = 1, RGB24 = 3, RGBA32 = 4, ARGB32 = 5, RGBAFloat = 20 }
	public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
	public enum AnimatorControllerParameterType { Float = 1, Int = 3, Bool = 4, Trigger = 9 }
	public enum ParticleSystemStopBehavior { StopEmittingAndClear = 0, StopEmitting = 1 }

	public enum HumanBodyBones
	{
		Hips = 0, LeftUpperLeg = 1, RightUpperLeg = 2, LeftLowerLeg = 3, RightLowerLeg = 4, LeftFoot = 5, RightFoot = 6,
		Spine = 7, Chest = 8, UpperChest = 54, Neck = 9, Head = 10, LeftShoulder = 11, RightShoulder = 12,
		LeftUpperArm = 13, RightUpperArm = 14, LeftLowerArm = 15, RightLowerArm = 16, LeftHand = 17, RightHand = 18,
		LeftToes = 19, RightToes = 20, LeftEye = 21, RightEye = 22, Jaw = 23,
		LeftThumbProximal = 24, LeftThumbIntermediate = 25, LeftThumbDistal = 26,
		LeftIndexProximal = 27, LeftIndexIntermediate = 28, LeftIndexDistal = 29,
		LeftMiddleProximal = 30, LeftMiddleIntermediate = 31, LeftMiddleDistal = 32,
		LeftRingProximal = 33, LeftRingIntermediate = 34, LeftRingDistal = 35,
		LeftLittleProximal = 36, LeftLittleIntermediate = 37, LeftLittleDistal = 38,
		RightThumbProximal = 39, RightThumbIntermediate = 40, RightThumbDistal = 41,
		RightIndexProximal = 42, RightIndexIntermediate = 43, RightIndexDistal = 44,
		RightMiddleProximal = 45, RightMiddleIntermediate = 46, RightMiddleDistal = 47,
		RightRingProximal = 48, RightRingIntermediate = 49, RightRingDistal = 50,
		RightLittleProximal = 51, RightLittleIntermediate = 52, RightLittleDistal = 53,
		LastBone = 55
	}

	public struct LayerMask
	{
		int m_Mask;
		public int value { get => m_Mask; set => m_Mask = value; }
		public static implicit operator int( LayerMask mask ) => mask.m_Mask;
		public static implicit operator LayerMask( int intVal ) { LayerMask m; m.m_Mask = intVal; return m; }

		static readonly string[] s_builtinNames =
		{
			"Default", "TransparentFX", "Ignore Raycast", "reserved3", "Water", "UI", "reserved6", "reserved7",
			"Interactive", "Player", "PlayerLocal", "Environment", "UiMenu", "Pickup", "PickupNoEnvironment", "StereoLeft",
			"StereoRight", "Walkthrough", "MirrorReflection", "InternalUI", "HardwareObjects", "reserved2", "reserved3b", "reserved4",
			"", "", "", "", "", "", "", ""
		};
		/// <summary>Layer names (VRChat defaults); can be changed by the loader.</summary>
		public static readonly string[] LayerNames = (string[])s_builtinNames.Clone();

		public static string LayerToName( int layer ) => layer >= 0 && layer < 32 ? LayerNames[layer] : "";
		public static int NameToLayer( string layerName )
		{
			for ( int i = 0; i < 32; i++ ) if ( LayerNames[i] == layerName && !string.IsNullOrEmpty( layerName ) ) return i;
			return -1;
		}
		public static int GetMask( params string[] layerNames )
		{
			int mask = 0;
			if ( layerNames == null ) return 0;
			foreach ( var n in layerNames )
			{
				int l = NameToLayer( n );
				if ( l != -1 ) mask |= 1 << l;
			}
			return mask;
		}
		public override string ToString() => m_Mask.ToString();
	}
}

namespace UnityEngine.Rendering
{
	public enum ShadowCastingMode { Off = 0, On = 1, TwoSided = 2, ShadowsOnly = 3 }
}
