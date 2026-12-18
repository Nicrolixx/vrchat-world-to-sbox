using System;

namespace VRC2Sbox.Extensions.LightVolumes
{
	/// <summary>
	/// s&amp;box stand-in of VRCLightVolumes.LightVolumeManager: carries the manager settings; the work is done by the
	/// static <see cref="LightVolumeRuntime"/>. Scripts see it as <see cref="VRCLightVolumes.LightVolumeManager"/>.
	/// </summary>
	[Title( "VRC Light Volume Manager" ), Category( "VRC2Sbox" ), Icon( "lightbulb" )]
	public sealed class LightVolumeManagerComponent : Sandbox.Component, IUnityWrappable
	{
		[Property] public bool LightProbesBlending { get => LightVolumeRuntime.LightProbesBlending; set { LightVolumeRuntime.LightProbesBlending = value; LightVolumeRuntime.MarkDirty(); } }
		[Property] public bool SharpBounds { get => LightVolumeRuntime.SharpBounds; set { LightVolumeRuntime.SharpBounds = value; LightVolumeRuntime.MarkDirty(); } }
		[Property] public bool AutoUpdateVolumes { get => LightVolumeRuntime.AutoUpdateVolumes; set { LightVolumeRuntime.AutoUpdateVolumes = value; LightVolumeRuntime.MarkDirty(); } }
		[Property] public int AdditiveMaxOverdraw { get => LightVolumeRuntime.AdditiveMaxOverdraw; set { LightVolumeRuntime.AdditiveMaxOverdraw = value; LightVolumeRuntime.MarkDirty(); } }
		[Property] public float LightsBrightnessCutoff
		{
			get => LightVolumeRuntime.LightsBrightnessCutoff;
			set
			{
				LightVolumeRuntime.LightsBrightnessCutoff = value;
				foreach ( var p in LightVolumeRuntime.PointLights ) p.IsRangeDirty = true;
				LightVolumeRuntime.MarkDirty();
			}
		}
		/// <summary>VRC2Sbox: global brightness multiplier of the Light Volume lighting (1 = as in VRChat).</summary>
		[Property] public float Intensity { get => LightVolumeRuntime.Intensity; set { LightVolumeRuntime.Intensity = value; LightVolumeRuntime.MarkDirty(); } }
		/// <summary>VRC2Sbox: add the Light Volume speculars in vrc2sbox_lit.shader.</summary>
		[Property] public bool Speculars { get => LightVolumeRuntime.Speculars; set { LightVolumeRuntime.Speculars = value; LightVolumeRuntime.MarkDirty(); } }

		protected override void OnEnabled() => LightVolumeRuntime.MarkDirty();
		protected override void OnDisabled() => LightVolumeRuntime.MarkDirty();

		public UnityEngine.Component CreateUnityWrapper() => new VRCLightVolumes.LightVolumeManager( this );
	}

	/// <summary>s&amp;box stand-in of VRCLightVolumes.LightVolumeInstance (one baked volume). Unity-space data.</summary>
	[Title( "VRC Light Volume" ), Category( "VRC2Sbox" ), Icon( "deblur" )]
	public sealed class LightVolumeComponent : Sandbox.Component, IUnityWrappable
	{
		bool m_IsDynamic, m_IsAdditive;
		UnityEngine.Color m_Color = UnityEngine.Color.white;
		float m_Intensity = 1f, m_Smooth = 0.25f, m_Weight;

		[Property] public bool IsDynamic { get => m_IsDynamic; set { if ( m_IsDynamic != value ) { m_IsDynamic = value; Changed(); } } }
		[Property] public bool IsAdditive { get => m_IsAdditive; set { if ( m_IsAdditive != value ) { m_IsAdditive = value; Changed(); } } }
		/// <summary>Tint as authored (gamma), like the Unity Color field.</summary>
		public UnityEngine.Color Color { get => m_Color; set { if ( m_Color != value ) { m_Color = value; Changed(); } } }
		[Property] public float Intensity { get => m_Intensity; set { if ( m_Intensity != value ) { m_Intensity = value; Changed(); } } }
		[Property] public float SmoothBlending { get => m_Smooth; set { if ( m_Smooth != value ) { m_Smooth = value; HasTransformData = false; Changed(); } } }
		[Property] public float Weight { get => m_Weight; set { if ( m_Weight != value ) { m_Weight = value; Changed(); } } }
		public int Order { get; set; } = int.MaxValue;
		public int RegistryIndex { get; set; } = -1;

		// Atlas regions (xyz = min, w = scale on x / y / z)
		public UnityEngine.Vector4 BoundsUvwMin0, BoundsUvwMin1, BoundsUvwMin2;
		public UnityEngine.Quaternion InvBakedRotation = UnityEngine.Quaternion.identity;

		// Transform-derived data (LightVolumeManager.UpdateLightVolumeTransformData), Unity space
		public UnityEngine.Matrix4x4 InvWorldMatrix = UnityEngine.Matrix4x4.identity;
		public UnityEngine.Vector3 InvLocalEdgeSmoothing;
		public UnityEngine.Vector3 RelativeRotationRow0 = new( 1, 0, 0 ), RelativeRotationRow1 = new( 0, 1, 0 );
		public bool IsRotated { get; private set; }
		public bool HasTransformData { get; internal set; }

		/// <summary>Like LightVolumeInstance.IsActive: enabled, active in hierarchy, non-zero intensity, non-black colour.</summary>
		public bool IsActive => SboxApi.Alive( this ) && Enabled && GameObject.Active && m_Intensity != 0 && m_Color != UnityEngine.Color.black;

		void Changed() => LightVolumeRuntime.MarkDirty();

		protected override void OnEnabled() { LightVolumeRuntime.Register( this ); LightVolumeRuntime.MarkDirty(); }
		protected override void OnDisabled() => LightVolumeRuntime.MarkDirty();
		protected override void OnDestroy() => LightVolumeRuntime.Unregister( this );

		/// <summary>Recomputes the inverse world matrix, edge smoothing and relative L1 rotation from the transform.</summary>
		public void UpdateTransformData()
		{
			var t = UnityEngine.GameObject.Wrap( GameObject )?.transform;
			if ( t is null ) return;
			var localToWorld = t.localToWorldMatrix;
			InvWorldMatrix = localToWorld.inverse;
			var relative = localToWorld.rotation * InvBakedRotation;
			IsRotated = MathF.Abs( relative.w ) < 0.999999f;
			var lossy = localToWorld.lossyScale;
			float safe = MathF.Max( m_Smooth, 0.00001f );
			InvLocalEdgeSmoothing = new UnityEngine.Vector3( lossy.x / safe, lossy.y / safe, lossy.z / safe );
			RelativeRotationRow0 = new UnityEngine.Vector3( 1, 0, 0 );
			RelativeRotationRow1 = new UnityEngine.Vector3( 0, 1, 0 );
			if ( IsRotated )
			{
				var rm = UnityEngine.Matrix4x4.Rotate( relative );
				var r0 = rm.GetRow( 0 );
				var r1 = rm.GetRow( 1 );
				RelativeRotationRow0 = new UnityEngine.Vector3( r0.x, r0.y, r0.z );
				RelativeRotationRow1 = new UnityEngine.Vector3( r1.x, r1.y, r1.z );
			}
			HasTransformData = true;
		}

		/// <summary>LightVolumeInstance.UpdateTransform(): explicit refresh of a non-dynamic volume that was moved.</summary>
		public void UpdateTransform() { UpdateTransformData(); Changed(); }

		public UnityEngine.Component CreateUnityWrapper() => new VRCLightVolumes.LightVolumeInstance( this );
	}

	/// <summary>s&amp;box stand-in of VRCLightVolumes.PointLightVolumeInstance (point, spot or area light volume). Unity-space data.</summary>
	[Title( "VRC Point Light Volume" ), Category( "VRC2Sbox" ), Icon( "light_mode" )]
	public sealed class PointLightVolumeComponent : Sandbox.Component, IUnityWrappable
	{
		bool m_IsDynamic;
		int m_LightType, m_Projection, m_CustomSource = -1;
		UnityEngine.Color m_Color = UnityEngine.Color.white;
		float m_Intensity = 100f, m_Shading = 1f, m_SourceSize = 0.025f, m_InvSqRange = 1f, m_Angle = 0.5235988f, m_ConeFalloff = 1f, m_CookieAspect = 1f, m_Weight;

		[Property] public bool IsDynamic { get => m_IsDynamic; set { if ( m_IsDynamic != value ) { m_IsDynamic = value; Changed(); } } }
		/// <summary>0 point, 1 spot, 2 area.</summary>
		[Property] public int LightType { get => m_LightType; set { if ( m_LightType != value ) { m_LightType = value; HasTransformData = false; IsRangeDirty = true; Changed(); } } }
		public UnityEngine.Color Color { get => m_Color; set { if ( m_Color != value ) { m_Color = value; IsRangeDirty = true; Changed(); } } }
		[Property] public float Intensity { get => m_Intensity; set { if ( m_Intensity != value ) { m_Intensity = value; IsRangeDirty = true; Changed(); } } }
		[Property] public float ShadingStrength { get => m_Shading; set { value = Math.Clamp( value, 0f, 1f ); if ( m_Shading != value ) { m_Shading = value; Changed(); } } }
		[Property] public float LightSourceSize { get => m_SourceSize; set { if ( m_SourceSize != value ) { m_SourceSize = value; IsRangeDirty = true; Changed(); } } }
		[Property] public float InverseSquaredRange { get => m_InvSqRange; set { if ( m_InvSqRange != value ) { m_InvSqRange = value; IsRangeDirty = true; Changed(); } } }
		/// <summary>Spot cone half angle (radians).</summary>
		[Property] public float Angle { get => m_Angle; set { if ( m_Angle != value ) { m_Angle = value; IsRangeDirty = true; Changed(); } } }
		[Property] public float ConeFalloff { get => m_ConeFalloff; set { if ( m_ConeFalloff != value ) { m_ConeFalloff = value; Changed(); } } }
		[Property] public float SpotCookieAspect { get => m_CookieAspect; set { if ( m_CookieAspect != value ) { m_CookieAspect = value; Changed(); } } }
		/// <summary>0 parametric, 1 LUT, 2 cookie / cubemap.</summary>
		[Property] public int ProjectionMode { get => m_Projection; set { if ( m_Projection != value ) { m_Projection = value; HasTransformData = false; IsRangeDirty = true; Changed(); } } }
		/// <summary>Index in the exported custom texture sources (extensions.lightVolumes.customTextures.sources), or -1.</summary>
		public int CustomSource { get => m_CustomSource; set { if ( m_CustomSource != value ) { m_CustomSource = value; Changed(); } } }
		[Property] public float Weight { get => m_Weight; set { if ( m_Weight != value ) { m_Weight = value; Changed(); } } }
		public int Order { get; set; } = int.MaxValue;
		public int RegistryIndex { get; set; } = -1;

		// Derived (PointLightVolumeInstance.UpdateTransform / UpdateScale / UpdateRotation), Unity space
		public UnityEngine.Vector3 Position;
		public UnityEngine.Vector3 Direction = UnityEngine.Vector3.forward;
		public UnityEngine.Quaternion Rotation = UnityEngine.Quaternion.identity;
		public float SquaredScale = 1f;
		public float Width = 1f, Height = 1f;
		public float AreaCookieMirror = 1f;
		public float SquaredRange = 1f;
		public bool IsRangeDirty = true;
		public bool HasTransformData { get; internal set; }
		public float OuterAngleCos => MathF.Cos( m_Angle );
		public float OuterAngleTan => MathF.Tan( m_Angle );

		public bool IsActive => SboxApi.Alive( this ) && Enabled && GameObject.Active && m_Intensity != 0 && m_Color != UnityEngine.Color.black;

		void Changed() => LightVolumeRuntime.MarkDirty();

		protected override void OnEnabled() { LightVolumeRuntime.Register( this ); LightVolumeRuntime.MarkDirty(); }
		protected override void OnDisabled() => LightVolumeRuntime.MarkDirty();
		protected override void OnDestroy() => LightVolumeRuntime.Unregister( this );

		/// <summary>Reads position, rotation and scale from the transform (Unity space).</summary>
		public void UpdateTransformData()
		{
			var t = UnityEngine.GameObject.Wrap( GameObject )?.transform;
			if ( t is null ) return;
			var localToWorld = t.localToWorldMatrix;
			var rot = t.rotation;
			var lossy = localToWorld.lossyScale;
			Position = t.position;
			if ( m_LightType == 2 )
			{
				Width = MathF.Max( MathF.Abs( lossy.x ), 0.001f );
				Height = MathF.Max( MathF.Abs( lossy.y ), 0.001f );
			}
			float avg = (MathF.Abs( lossy.x ) + MathF.Abs( lossy.y ) + MathF.Abs( lossy.z )) / 3f;
			float sq = avg * avg;
			if ( sq != SquaredScale ) IsRangeDirty = true;
			SquaredScale = sq;

			if ( m_LightType == 2 )
			{
				Rotation = rot;
				// RefreshAreaCookieMirror
				var cx = localToWorld.GetColumn( 0 );
				var cy = localToWorld.GetColumn( 1 );
				bool flipX = UnityEngine.Vector3.Dot( new UnityEngine.Vector3( cx.x, cx.y, cx.z ), rot * UnityEngine.Vector3.right ) < 0f;
				bool flipY = UnityEngine.Vector3.Dot( new UnityEngine.Vector3( cy.x, cy.y, cy.z ), rot * UnityEngine.Vector3.up ) < 0f;
				AreaCookieMirror = (flipY ? 2f : 1f) * (flipX ? -1f : 1f);
			}
			else if ( m_LightType == 1 && m_Projection != 2 )
			{
				Direction = rot * UnityEngine.Vector3.forward;
			}
			else if ( m_Projection != 0 )
			{
				Rotation = UnityEngine.Quaternion.Inverse( rot );
			}
			HasTransformData = true;
		}

		public void UpdateTransform() { UpdateTransformData(); Changed(); }

		public UnityEngine.Component CreateUnityWrapper() => new VRCLightVolumes.PointLightVolumeInstance( this );
	}
}
