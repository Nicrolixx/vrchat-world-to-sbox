using System;
using System.Collections.Generic;
using VRC2Sbox;
using VRC2Sbox.Extensions.LightVolumes;

// =====================================================================================
// Script-facing wrappers of the VRC Light Volumes behaviours, in the namespace of the original scripts (VRCLightVolumes),
// so transpiled UdonSharp code that references LightVolumeInstance / PointLightVolumeInstance / LightVolumeManager
// compiles and runs unchanged. They also implement IUdonEventReceiver, so Udon VM programs (graphs) can drive them the
// way they drive the original UdonSharpBehaviours: SetProgramVariable("Color", c) (fires the _onVarChange_ logic),
// GetProgramVariable, SendCustomEvent("UpdateTransform")...
// Only the members scripts use at runtime are provided; editor/baking/shadow members are inert.
// =====================================================================================

namespace VRCLightVolumes
{
	/// <summary>Common base: UnityEngine wrapper of a native Light Volumes component + IUdonEventReceiver emulation.</summary>
	public abstract class LightVolumesBehaviour : UnityEngine.MonoBehaviour, VRC.Udon.Common.Interfaces.IUdonEventReceiver
	{
		protected abstract Sandbox.Component Native { get; }
		public override Sandbox.Component NativeComponent => Native;
		protected bool Ok => SboxApi.Alive( Native );

		/// <summary>Runs a parameterless public method by name (SendCustomEvent).</summary>
		protected abstract bool Invoke( string method );
		/// <summary>Writes a public field by name, with its change callback (SetProgramVariable).</summary>
		protected abstract bool SetField( string name, object value );
		/// <summary>Reads a public field by name (GetProgramVariable); found = false if unknown.</summary>
		protected abstract object GetField( string name, out bool found );

		public void SendCustomEvent( string eventName )
		{
			if ( string.IsNullOrEmpty( eventName ) ) return;
			try
			{
				if ( !Invoke( eventName ) )
					SboxApi.WarnOnce( "lv-ev:" + GetType().Name + "." + eventName, $"[VRC2Sbox] {GetType().Name}: event '{eventName}' is not supported." );
			}
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {GetType().Name}.{eventName}: {e.Message}" ); }
		}

		// Light Volumes behaviours are not synced (BehaviourSyncMode.None): network events run locally for "All" / "Self".
		public void SendCustomNetworkEvent( VRC.Udon.Common.Interfaces.NetworkEventTarget target, string eventName )
		{
			if ( target == VRC.Udon.Common.Interfaces.NetworkEventTarget.All || target == VRC.Udon.Common.Interfaces.NetworkEventTarget.Self || target == VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner )
				SendCustomEvent( eventName );
		}

		public void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update )
			=> VrcFrameSystem.Schedule( MathF.Max( 0f, delaySeconds ), () => SendCustomEvent( eventName ) );

		public void SendCustomEventDelayedFrames( string eventName, int delayFrames, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update )
			=> VrcFrameSystem.Schedule( 0f, () => SendCustomEvent( eventName ) ); // approximation: next frame

		public void SetProgramVariable( string symbolName, object value )
		{
			try
			{
				if ( !SetField( symbolName, value ) )
					SboxApi.WarnOnce( "lv-set:" + GetType().Name + "." + symbolName, $"[VRC2Sbox] {GetType().Name}: variable '{symbolName}' is not supported." );
			}
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {GetType().Name}.{symbolName}: {e.Message}" ); }
		}

		public object GetProgramVariable( string symbolName )
		{
			var v = GetField( symbolName, out bool found );
			if ( !found ) SboxApi.WarnOnce( "lv-get:" + GetType().Name + "." + symbolName, $"[VRC2Sbox] {GetType().Name}: variable '{symbolName}' is not supported." );
			return v;
		}

		public void RequestSerialization() { }
		public bool DisableInteractive { get; set; } = true;
		public string InteractionText { get; set; } = "";

		protected static T Conv<T>( object v ) => VrcConvert.To<T>( v );
	}

	// ------------------------------------------------------------------------------------------------ manager

	/// <summary>Wrapper of <see cref="LightVolumeManagerComponent"/> (VRCLightVolumes.LightVolumeManager).</summary>
	public class LightVolumeManager : LightVolumesBehaviour
	{
		readonly LightVolumeManagerComponent m_C;
		public LightVolumeManager( LightVolumeManagerComponent c ) { m_C = c; }
		protected override Sandbox.Component Native => m_C;
		static readonly string[] s_names = { "VRCLightVolumes.LightVolumeManager", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public bool LightProbesBlending { get => LightVolumeRuntime.LightProbesBlending; set { if ( Ok ) m_C.LightProbesBlending = value; } }
		public bool SharpBounds { get => LightVolumeRuntime.SharpBounds; set { if ( Ok ) m_C.SharpBounds = value; } }
		public bool AutoUpdateVolumes { get => LightVolumeRuntime.AutoUpdateVolumes; set { if ( Ok ) m_C.AutoUpdateVolumes = value; } }
		public bool AutoUpdateTextures { get; set; } = true;
		public int AdditiveMaxOverdraw { get => LightVolumeRuntime.AdditiveMaxOverdraw; set { if ( Ok ) m_C.AdditiveMaxOverdraw = value; } }
		public float LightsBrightnessCutoff { get => LightVolumeRuntime.LightsBrightnessCutoff; set { if ( Ok ) m_C.LightsBrightnessCutoff = value; } }
		public bool Clustering { get; set; }
		public bool ForceSceneLighting { get; set; }
		public int CubemapsCount => LightVolumeRuntime.CubemapsCount;
		public int EnabledCount => LightVolumeRuntime.EnabledCount;
		public int[] EnabledIDs => LightVolumeRuntime.EnabledIDs;

		public LightVolumeInstance[] LightVolumeInstances
		{
			get
			{
				var list = new List<LightVolumeInstance>();
				foreach ( var v in LightVolumeRuntime.Volumes ) if ( UnityEngine.Component.WrapNative( v ) is LightVolumeInstance w ) list.Add( w );
				return list.ToArray();
			}
		}
		public PointLightVolumeInstance[] PointLightVolumeInstances
		{
			get
			{
				var list = new List<PointLightVolumeInstance>();
				foreach ( var p in LightVolumeRuntime.PointLights ) if ( UnityEngine.Component.WrapNative( p ) is PointLightVolumeInstance w ) list.Add( w );
				return list.ToArray();
			}
		}

		public void UpdateVolumes() => LightVolumeRuntime.MarkDirty();
		public void RequestUpdateVolumes() => LightVolumeRuntime.MarkDirty();
		public void SetForceSceneLighting( bool enabled ) { ForceSceneLighting = enabled; }
		public void SetClustering( bool enabled ) { Clustering = enabled; }
		public void RecalculatePointLightRange( PointLightVolumeInstance instance ) { if ( instance?.Component != null ) LightVolumeRuntime.ComputePointLightRange( instance.Component ); }
		public void InitializeLightVolume( LightVolumeInstance v ) => LightVolumeRuntime.MarkDirty();
		public void DeinitializeLightVolume( LightVolumeInstance v ) => LightVolumeRuntime.MarkDirty();
		public void InitializePointLightVolume( PointLightVolumeInstance p ) => LightVolumeRuntime.MarkDirty();
		public void ReinitializeCustomTextures() => LightVolumeRuntime.MarkDirty();
		public int GetPointLightCustomID( PointLightVolumeInstance instance )
		{
			var c = instance?.Component;
			if ( c == null || c.ProjectionMode == 0 || c.CustomSource < 0 || c.CustomSource >= LightVolumeRuntime.Sources.Count ) return -1;
			return LightVolumeRuntime.Sources[c.CustomSource].ResolvedId;
		}

		protected override bool Invoke( string m )
		{
			switch ( m )
			{
				case "UpdateVolumes": case "RequestUpdateVolumes": case "UpdateProcess": case "ReinitializeCustomTextures": case "ReinitializeShadowTextures": LightVolumeRuntime.MarkDirty(); return true;
				default: return false;
			}
		}

		protected override bool SetField( string n, object v )
		{
			switch ( n )
			{
				case "LightProbesBlending": LightProbesBlending = Conv<bool>( v ); return true;
				case "SharpBounds": SharpBounds = Conv<bool>( v ); return true;
				case "AutoUpdateVolumes": AutoUpdateVolumes = Conv<bool>( v ); return true;
				case "AutoUpdateTextures": AutoUpdateTextures = Conv<bool>( v ); return true;
				case "AdditiveMaxOverdraw": AdditiveMaxOverdraw = Conv<int>( v ); return true;
				case "LightsBrightnessCutoff": LightsBrightnessCutoff = Conv<float>( v ); return true;
				case "Clustering": Clustering = Conv<bool>( v ); return true;
				case "ForceSceneLighting": ForceSceneLighting = Conv<bool>( v ); return true;
				default: return false;
			}
		}

		protected override object GetField( string n, out bool found )
		{
			found = true;
			switch ( n )
			{
				case "LightProbesBlending": return LightProbesBlending;
				case "SharpBounds": return SharpBounds;
				case "AutoUpdateVolumes": return AutoUpdateVolumes;
				case "AutoUpdateTextures": return AutoUpdateTextures;
				case "AdditiveMaxOverdraw": return AdditiveMaxOverdraw;
				case "LightsBrightnessCutoff": return LightsBrightnessCutoff;
				case "Clustering": return Clustering;
				case "ForceSceneLighting": return ForceSceneLighting;
				case "LightVolumeInstances": return LightVolumeInstances;
				case "PointLightVolumeInstances": return PointLightVolumeInstances;
				case "CubemapsCount": return CubemapsCount;
				case "EnabledCount": case "_enabledCount": return EnabledCount;
				case "EnabledIDs": case "_enabledIDs": return EnabledIDs;
				default: found = false; return null;
			}
		}
	}

	// ------------------------------------------------------------------------------------------------ volume

	/// <summary>Wrapper of <see cref="LightVolumeComponent"/> (VRCLightVolumes.LightVolumeInstance).</summary>
	public class LightVolumeInstance : LightVolumesBehaviour
	{
		readonly LightVolumeComponent m_C;
		public LightVolumeInstance( LightVolumeComponent c ) { m_C = c; }
		protected override Sandbox.Component Native => m_C;
		public LightVolumeComponent Component => m_C;
		static readonly string[] s_names = { "VRCLightVolumes.LightVolumeInstance", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public bool IsDynamic { get => Ok && m_C.IsDynamic; set { if ( Ok ) m_C.IsDynamic = value; } }
		public bool IsAdditive { get => Ok && m_C.IsAdditive; set { if ( Ok ) m_C.IsAdditive = value; } }
		public UnityEngine.Color Color { get => Ok ? m_C.Color : UnityEngine.Color.white; set { if ( Ok ) m_C.Color = value; } }
		public float Intensity { get => Ok ? m_C.Intensity : 0f; set { if ( Ok ) m_C.Intensity = value; } }
		public float SmoothBlending { get => Ok ? m_C.SmoothBlending : 0f; set { if ( Ok ) m_C.SmoothBlending = value; } }
		public UnityEngine.Vector4 InvLocalEdgeSmoothing
		{
			get { if ( !Ok ) return default; var e = m_C.InvLocalEdgeSmoothing; return new UnityEngine.Vector4( e.x, e.y, e.z, 0f ); }
			set { }
		}
		public UnityEngine.Vector4 BoundsUvwMin0 { get => Ok ? m_C.BoundsUvwMin0 : default; set { if ( Ok ) { m_C.BoundsUvwMin0 = value; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Vector4 BoundsUvwMin1 { get => Ok ? m_C.BoundsUvwMin1 : default; set { if ( Ok ) { m_C.BoundsUvwMin1 = value; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Vector4 BoundsUvwMin2 { get => Ok ? m_C.BoundsUvwMin2 : default; set { if ( Ok ) { m_C.BoundsUvwMin2 = value; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Quaternion InvBakedRotation { get => Ok ? m_C.InvBakedRotation : UnityEngine.Quaternion.identity; set { if ( Ok ) { m_C.InvBakedRotation = value; m_C.HasTransformData = false; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Matrix4x4 InvWorldMatrix { get => Ok ? m_C.InvWorldMatrix : UnityEngine.Matrix4x4.identity; set { } }
		public UnityEngine.Vector3 RelativeRotationRow0 { get => Ok ? m_C.RelativeRotationRow0 : default; set { } }
		public UnityEngine.Vector3 RelativeRotationRow1 { get => Ok ? m_C.RelativeRotationRow1 : default; set { } }
		public bool IsRotated { get => Ok && m_C.IsRotated; set { } }
		public float RegistryWeight { get => Ok ? m_C.Weight : 0f; set { if ( Ok ) m_C.Weight = value; } }
		public int RegistryOrder { get => Ok ? m_C.Order : int.MaxValue; set { if ( Ok ) { m_C.Order = value; LightVolumeRuntime.MarkDirty(); } } }
		public bool IsActive { get => Ok && m_C.IsActive; set { } }
		// Colour correction and baking settings are baked into the atlas: stored, no runtime effect (as in VRChat)
		public float Exposure { get; set; }
		public float Shadows { get; set; }
		public float Highlights { get; set; }
		public UnityEngine.Texture Texture0 { get; set; }
		public UnityEngine.Texture Texture1 { get; set; }
		public UnityEngine.Texture Texture2 { get; set; }
		public LightVolumeManager LightVolumeManager
		{
			get => LightVolumeRuntime.Manager != null ? UnityEngine.Component.WrapNative( LightVolumeRuntime.Manager ) as LightVolumeManager : null;
			set { }
		}

		public void SetDynamic( bool isDynamic ) => IsDynamic = isDynamic;
		public void SetAdditive( bool isAdditive ) => IsAdditive = isAdditive;
		public void SetColor( UnityEngine.Color color ) => Color = color;
		public void SetIntensity( float intensity ) => Intensity = intensity;
		public void SetColorAndIntensity( UnityEngine.Color color, float intensity ) { Color = color; Intensity = intensity; }
		public void SetWeight( float weight ) => RegistryWeight = weight;
		public void SetSmoothBlending( float radius ) => SmoothBlending = radius;
		public void UpdateTransform() { if ( Ok ) m_C.UpdateTransform(); }

		protected override bool Invoke( string m )
		{
			switch ( m )
			{
				case "UpdateTransform": UpdateTransform(); return true;
				case "_onVarChange_Color": case "_onVarChange_Intensity": case "_onVarChange_IsDynamic": case "_onVarChange_IsAdditive":
					LightVolumeRuntime.MarkDirty(); return true;
				default: return false;
			}
		}

		protected override bool SetField( string n, object v )
		{
			switch ( n )
			{
				case "IsDynamic": IsDynamic = Conv<bool>( v ); return true;
				case "IsAdditive": IsAdditive = Conv<bool>( v ); return true;
				case "Color": Color = Conv<UnityEngine.Color>( v ); return true;
				case "Intensity": Intensity = Conv<float>( v ); return true;
				case "SmoothBlending": SmoothBlending = Conv<float>( v ); return true;
				case "RegistryWeight": RegistryWeight = Conv<float>( v ); return true;
				case "RegistryOrder": RegistryOrder = Conv<int>( v ); return true;
				case "BoundsUvwMin0": BoundsUvwMin0 = Conv<UnityEngine.Vector4>( v ); return true;
				case "BoundsUvwMin1": BoundsUvwMin1 = Conv<UnityEngine.Vector4>( v ); return true;
				case "BoundsUvwMin2": BoundsUvwMin2 = Conv<UnityEngine.Vector4>( v ); return true;
				case "InvBakedRotation": InvBakedRotation = Conv<UnityEngine.Quaternion>( v ); return true;
				case "Exposure": Exposure = Conv<float>( v ); return true;
				case "Shadows": Shadows = Conv<float>( v ); return true;
				case "Highlights": Highlights = Conv<float>( v ); return true;
				case "LightVolumeManager": return true;
				// U# method parameters ("__0_color__param"...) are not needed: transpiled scripts call the methods directly
				default: return false;
			}
		}

		protected override object GetField( string n, out bool found )
		{
			found = true;
			switch ( n )
			{
				case "IsDynamic": return IsDynamic;
				case "IsAdditive": return IsAdditive;
				case "Color": return Color;
				case "Intensity": return Intensity;
				case "SmoothBlending": return SmoothBlending;
				case "InvLocalEdgeSmoothing": return InvLocalEdgeSmoothing;
				case "BoundsUvwMin0": return BoundsUvwMin0;
				case "BoundsUvwMin1": return BoundsUvwMin1;
				case "BoundsUvwMin2": return BoundsUvwMin2;
				case "InvBakedRotation": return InvBakedRotation;
				case "InvWorldMatrix": return InvWorldMatrix;
				case "RelativeRotationRow0": return RelativeRotationRow0;
				case "RelativeRotationRow1": return RelativeRotationRow1;
				case "IsRotated": return IsRotated;
				case "RegistryWeight": return RegistryWeight;
				case "RegistryOrder": return RegistryOrder;
				case "IsActive": return IsActive;
				case "Exposure": return Exposure;
				case "Shadows": return Shadows;
				case "Highlights": return Highlights;
				case "LightVolumeManager": return LightVolumeManager;
				default: found = false; return null;
			}
		}
	}

	// ------------------------------------------------------------------------------------------------ point light volume

	/// <summary>Wrapper of <see cref="PointLightVolumeComponent"/> (VRCLightVolumes.PointLightVolumeInstance).</summary>
	public class PointLightVolumeInstance : LightVolumesBehaviour
	{
		readonly PointLightVolumeComponent m_C;
		public PointLightVolumeInstance( PointLightVolumeComponent c ) { m_C = c; }
		protected override Sandbox.Component Native => m_C;
		public PointLightVolumeComponent Component => m_C;
		static readonly string[] s_names = { "VRCLightVolumes.PointLightVolumeInstance", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		UnityEngine.Texture m_CustomTexture;
		UnityEngine.Material m_CustomMaterial;

		public bool IsDynamic { get => Ok && m_C.IsDynamic; set { if ( Ok ) m_C.IsDynamic = value; } }
		public int LightType { get => Ok ? m_C.LightType : 0; set { if ( Ok ) m_C.LightType = value; } }
		public UnityEngine.Color Color { get => Ok ? m_C.Color : UnityEngine.Color.white; set { if ( Ok ) m_C.Color = value; } }
		public float Intensity { get => Ok ? m_C.Intensity : 0f; set { if ( Ok ) m_C.Intensity = value; } }
		public float ShadingStrength { get => Ok ? m_C.ShadingStrength : 0f; set { if ( Ok ) m_C.ShadingStrength = value; } }
		public UnityEngine.Vector3 Position { get => Ok ? m_C.Position : default; set { if ( Ok ) { m_C.Position = value; LightVolumeRuntime.MarkDirty(); } } }
		public float LightSourceSize { get => Ok ? m_C.LightSourceSize : 0f; set { if ( Ok ) m_C.LightSourceSize = value; } }
		public float InverseSquaredRange { get => Ok ? m_C.InverseSquaredRange : 0f; set { if ( Ok ) m_C.InverseSquaredRange = value; } }
		public float Width { get => Ok ? m_C.Width : 1f; set { if ( Ok ) { m_C.Width = value; m_C.IsRangeDirty = true; LightVolumeRuntime.MarkDirty(); } } }
		public float Height { get => Ok ? m_C.Height : 1f; set { if ( Ok ) { m_C.Height = value; m_C.IsRangeDirty = true; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Vector3 Direction { get => Ok ? m_C.Direction : UnityEngine.Vector3.forward; set { if ( Ok ) { m_C.Direction = value; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Quaternion Rotation { get => Ok ? m_C.Rotation : UnityEngine.Quaternion.identity; set { if ( Ok ) { m_C.Rotation = value; LightVolumeRuntime.MarkDirty(); } } }
		public float ConeFalloff { get => Ok ? m_C.ConeFalloff : 1f; set { if ( Ok ) m_C.ConeFalloff = value; } }
		public float Angle { get => Ok ? m_C.Angle : 0f; set { if ( Ok ) m_C.Angle = value; } }
		public float OuterAngleCos { get => Ok ? m_C.OuterAngleCos : 1f; set { } }
		public float OuterAngleTan { get => Ok ? m_C.OuterAngleTan : 0f; set { } }
		public float SpotCookieAspect { get => Ok ? m_C.SpotCookieAspect : 1f; set { if ( Ok ) m_C.SpotCookieAspect = value; } }
		public float SquaredRange { get => Ok ? m_C.SquaredRange : 0f; set { if ( Ok ) { m_C.SquaredRange = value; LightVolumeRuntime.MarkDirty(); } } }
		public float SquaredScale { get => Ok ? m_C.SquaredScale : 1f; set { if ( Ok ) { m_C.SquaredScale = value; m_C.IsRangeDirty = true; LightVolumeRuntime.MarkDirty(); } } }
		public int ProjectionMode { get => Ok ? m_C.ProjectionMode : 0; set { if ( Ok ) m_C.ProjectionMode = value; } }
		public float RegistryWeight { get => Ok ? m_C.Weight : 0f; set { if ( Ok ) m_C.Weight = value; } }
		public int RegistryOrder { get => Ok ? m_C.Order : int.MaxValue; set { if ( Ok ) { m_C.Order = value; LightVolumeRuntime.MarkDirty(); } } }
		public bool IsActive { get => Ok && m_C.IsActive; set { } }
		public bool IsRangeDirty { get => Ok && m_C.IsRangeDirty; set { if ( Ok ) m_C.IsRangeDirty = value; } }
		public float AreaCookieMirror { get => Ok ? m_C.AreaCookieMirror : 1f; set { if ( Ok ) { m_C.AreaCookieMirror = value; LightVolumeRuntime.MarkDirty(); } } }
		public UnityEngine.Texture CustomTexture { get => m_CustomTexture; set => m_CustomTexture = value; }
		public UnityEngine.Material CustomTextureMaterial { get => m_CustomMaterial; set => m_CustomMaterial = value; }
		public bool AutoUpdateCustomTexture { get; set; }
		// Shadows are not supported: inert members kept for script compatibility
		public bool Shadows { get; set; }
		public float ShadowMapID { get; set; } = -1f;
		public UnityEngine.Texture ShadowMapTexture { get; set; }
		public UnityEngine.Material ShadowMapMaterial { get; set; }
		public bool WorldSpaceShadows { get; set; }
		public bool BakeInGame { get; set; }
		public LightVolumeManager LightVolumeManager
		{
			get => LightVolumeRuntime.Manager != null ? UnityEngine.Component.WrapNative( LightVolumeRuntime.Manager ) as LightVolumeManager : null;
			set { }
		}

		public void SetDynamic( bool isDynamic ) => IsDynamic = isDynamic;
		public void SetWeight( float weight ) => RegistryWeight = weight;
		public void SetColor( UnityEngine.Color color ) => Color = color;
		public void SetIntensity( float intensity ) => Intensity = intensity;
		public void SetColorAndIntensity( UnityEngine.Color color, float intensity ) { Color = color; Intensity = intensity; }
		public void SetShadingStrength( float shadingStrength ) => ShadingStrength = shadingStrength;
		public void SetSpotCookieAspect( float aspect ) => SpotCookieAspect = MathF.Max( MathF.Abs( aspect ), 0.001f );

		public void SetLightSourceSize( float size )
		{
			if ( !Ok ) return;
			float safe = MathF.Max( MathF.Abs( size ), 0.0001f );
			m_C.LightSourceSize = safe;
			m_C.InverseSquaredRange = 1f / (safe * safe);
		}

		public void SetPointLight() { if ( Ok ) { m_C.LightType = 0; m_C.UpdateTransform(); } }

		public void SetSpotLight( float angleDeg, float falloff )
		{
			if ( !Ok ) return;
			float angle = angleDeg * UnityEngine.Mathf.Deg2Rad * 0.5f;
			m_C.LightType = 1;
			m_C.Angle = angle;
			if ( m_C.ProjectionMode != 2 )
				m_C.ConeFalloff = 1f / (MathF.Cos( angle * (1.0f - Math.Clamp( falloff, 0f, 1f )) ) - MathF.Cos( angle ));
			m_C.UpdateTransform();
		}

		public void SetSpotLight( float angleDeg )
		{
			if ( !Ok ) return;
			m_C.LightType = 1;
			m_C.Angle = angleDeg * UnityEngine.Mathf.Deg2Rad * 0.5f;
			m_C.UpdateTransform();
		}

		public void SetAreaLight() { if ( Ok ) { m_C.LightType = 2; m_C.UpdateTransform(); } }

		public void SetParametric() { if ( Ok ) { m_C.ProjectionMode = 0; m_C.UpdateTransform(); } }

		public void SetLut()
		{
			if ( !Ok ) return;
			if ( m_C.CustomSource < 0 ) WarnNoSource( m_CustomTexture );
			m_C.ProjectionMode = 1;
			m_C.UpdateTransform();
		}

		public void SetCustomTexture()
		{
			if ( !Ok ) return;
			if ( m_CustomTexture != null ) BindSource( m_CustomTexture );
			if ( m_C.CustomSource < 0 ) WarnNoSource( m_CustomTexture );
			m_C.ProjectionMode = 2;
			m_C.UpdateTransform();
		}

		public void SetCustomTexture( UnityEngine.Texture texture ) => SetCustomTexture( texture, false, false );

		public void SetCustomTexture( UnityEngine.Texture texture, bool isCubemap, bool autoUpdate )
		{
			if ( !Ok ) return;
			m_CustomTexture = texture;
			m_CustomMaterial = null;
			AutoUpdateCustomTexture = texture != null && autoUpdate;
			if ( texture == null ) { SetParametric(); return; }
			BindSource( texture );
			if ( m_C.CustomSource < 0 ) { WarnNoSource( texture ); SetParametric(); return; }
			m_C.ProjectionMode = 2;
			m_C.UpdateTransform();
		}

		public void SetCustomMaterial( UnityEngine.Material material ) => SetCustomMaterial( material, true );

		public void SetCustomMaterial( UnityEngine.Material material, bool autoUpdate )
		{
			m_CustomMaterial = material;
			SboxApi.WarnOnce( "lv-custommat", "[VRC2Sbox] Light Volumes: material-driven cookies are not supported (parametric fallback)." );
			SetParametric();
		}

		// Only textures exported with the world (custom texture array) can be used: matched by name
		void BindSource( UnityEngine.Texture texture )
		{
			int i = texture != null ? LightVolumeRuntime.FindSource( texture.name ) : -1;
			if ( i >= 0 ) m_C.CustomSource = i;
		}

		static void WarnNoSource( UnityEngine.Texture texture )
			=> SboxApi.WarnOnce( "lv-nosrc:" + texture?.name, $"[VRC2Sbox] Light Volumes: texture '{texture?.name}' was not exported in the custom texture array: cannot be used at runtime." );

		public void UpdateTransform() { if ( Ok ) m_C.UpdateTransform(); }
		public void UpdatePosition() { if ( Ok ) m_C.UpdateTransform(); }
		public void UpdateRotation() { if ( Ok ) m_C.UpdateTransform(); }
		public void UpdateScale() { if ( Ok ) m_C.UpdateTransform(); }

		protected override bool Invoke( string m )
		{
			switch ( m )
			{
				case "UpdateTransform": case "UpdatePosition": case "UpdateRotation": case "UpdateScale": UpdateTransform(); return true;
				case "SetPointLight": SetPointLight(); return true;
				case "SetAreaLight": SetAreaLight(); return true;
				case "SetParametric": SetParametric(); return true;
				case "SetLut": SetLut(); return true;
				case "SetCustomTexture": SetCustomTexture(); return true;
				case "_onVarChange_Color": case "_onVarChange_Intensity": case "_onVarChange_ShadingStrength": case "_onVarChange_IsDynamic":
					m_C.IsRangeDirty = true; LightVolumeRuntime.MarkDirty(); return true;
				case "BakeShadowsInGame": case "BakeInGameShadows":
					SboxApi.WarnOnce( "lv-shadowbake", "[VRC2Sbox] Light Volumes: runtime shadow baking is not supported." ); return true;
				default: return false;
			}
		}

		protected override bool SetField( string n, object v )
		{
			switch ( n )
			{
				case "IsDynamic": IsDynamic = Conv<bool>( v ); return true;
				case "LightType": LightType = Conv<int>( v ); return true;
				case "Color": Color = Conv<UnityEngine.Color>( v ); return true;
				case "Intensity": Intensity = Conv<float>( v ); return true;
				case "ShadingStrength": ShadingStrength = Conv<float>( v ); return true;
				case "Position": Position = Conv<UnityEngine.Vector3>( v ); return true;
				case "LightSourceSize": LightSourceSize = Conv<float>( v ); return true;
				case "InverseSquaredRange": InverseSquaredRange = Conv<float>( v ); return true;
				case "Width": Width = Conv<float>( v ); return true;
				case "Height": Height = Conv<float>( v ); return true;
				case "Direction": Direction = Conv<UnityEngine.Vector3>( v ); return true;
				case "Rotation": Rotation = Conv<UnityEngine.Quaternion>( v ); return true;
				case "ConeFalloff": ConeFalloff = Conv<float>( v ); return true;
				case "Angle": Angle = Conv<float>( v ); return true;
				case "SpotCookieAspect": SpotCookieAspect = Conv<float>( v ); return true;
				case "SquaredRange": SquaredRange = Conv<float>( v ); return true;
				case "SquaredScale": SquaredScale = Conv<float>( v ); return true;
				case "ProjectionMode": ProjectionMode = Conv<int>( v ); return true;
				case "RegistryWeight": RegistryWeight = Conv<float>( v ); return true;
				case "RegistryOrder": RegistryOrder = Conv<int>( v ); return true;
				case "CustomTexture": CustomTexture = v as UnityEngine.Texture; return true;
				case "CustomTextureMaterial": CustomTextureMaterial = v as UnityEngine.Material; return true;
				case "AutoUpdateCustomTexture": AutoUpdateCustomTexture = Conv<bool>( v ); return true;
				case "AreaCookieMirror": AreaCookieMirror = Conv<float>( v ); return true;
				case "Shadows": Shadows = Conv<bool>( v ); return true;
				case "LightVolumeManager": return true;
				default: return false;
			}
		}

		protected override object GetField( string n, out bool found )
		{
			found = true;
			switch ( n )
			{
				case "IsDynamic": return IsDynamic;
				case "LightType": return LightType;
				case "Color": return Color;
				case "Intensity": return Intensity;
				case "ShadingStrength": return ShadingStrength;
				case "Position": return Position;
				case "LightSourceSize": return LightSourceSize;
				case "InverseSquaredRange": return InverseSquaredRange;
				case "Width": return Width;
				case "Height": return Height;
				case "Direction": return Direction;
				case "Rotation": return Rotation;
				case "ConeFalloff": return ConeFalloff;
				case "Angle": return Angle;
				case "OuterAngleCos": return OuterAngleCos;
				case "OuterAngleTan": return OuterAngleTan;
				case "SpotCookieAspect": return SpotCookieAspect;
				case "SquaredRange": return SquaredRange;
				case "SquaredScale": return SquaredScale;
				case "ProjectionMode": return ProjectionMode;
				case "RegistryWeight": return RegistryWeight;
				case "RegistryOrder": return RegistryOrder;
				case "IsActive": return IsActive;
				case "CustomTexture": return CustomTexture;
				case "CustomTextureMaterial": return CustomTextureMaterial;
				case "AutoUpdateCustomTexture": return AutoUpdateCustomTexture;
				case "AreaCookieMirror": return AreaCookieMirror;
				case "Shadows": return Shadows;
				case "LightVolumeManager": return LightVolumeManager;
				default: found = false; return null;
			}
		}
	}

	// ------------------------------------------------------------------------------------------------ helpers (AudioLink, TV GI)

	public enum AudioLinkBand { Bass = 0, LowMid = 1, HighMid = 2, Treble = 3, Volume = 4 }

	public enum AudioLinkColor { Auto = -1, ThemeColor0 = 0, ThemeColor1 = 1, ThemeColor2 = 2, ThemeColor3 = 3, OverrideColor = 4, NoChange = 5 }

	/// <summary>Wrapper of <see cref="LightVolumeAudioLinkComponent"/> (VRCLightVolumes.LightVolumeAudioLink).</summary>
	public class LightVolumeAudioLink : LightVolumesBehaviour
	{
		readonly LightVolumeAudioLinkComponent m_C;
		public LightVolumeAudioLink( LightVolumeAudioLinkComponent c ) { m_C = c; }
		protected override Sandbox.Component Native => m_C;
		static readonly string[] s_names = { "VRCLightVolumes.LightVolumeAudioLink", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public AudioLinkBand AudioBand { get => Ok ? (AudioLinkBand)m_C.AudioBand : AudioLinkBand.Bass; set { if ( Ok ) m_C.AudioBand = (int)value; } }
		public int Delay { get => Ok ? m_C.Delay : 0; set { if ( Ok ) m_C.Delay = value; } }
		public bool SmoothingEnabled { get => Ok && m_C.SmoothingEnabled; set { if ( Ok ) m_C.SmoothingEnabled = value; } }
		public float Smoothing { get => Ok ? m_C.Smoothing : 0f; set { if ( Ok ) m_C.Smoothing = value; } }
		public bool Invert { get => Ok && m_C.Invert; set { if ( Ok ) m_C.Invert = value; } }
		public float MinimumAdd { get => Ok ? m_C.MinimumAdd : 0f; set { if ( Ok ) m_C.MinimumAdd = value; } }
		public float MaximumAdd { get => Ok ? m_C.MaximumAdd : 0f; set { if ( Ok ) m_C.MaximumAdd = value; } }
		public float MinimumMultiply { get => Ok ? m_C.MinimumMultiply : 1f; set { if ( Ok ) m_C.MinimumMultiply = value; } }
		public float MaximumMultiply { get => Ok ? m_C.MaximumMultiply : 1f; set { if ( Ok ) m_C.MaximumMultiply = value; } }
		public AudioLinkColor ColorMode { get => Ok ? (AudioLinkColor)m_C.ColorMode : AudioLinkColor.Auto; set { if ( Ok ) m_C.ColorMode = (int)value; } }
		public bool NormalizeColors { get => Ok && m_C.NormalizeColors; set { if ( Ok ) m_C.NormalizeColors = value; } }
		public UnityEngine.Color Color { get => Ok ? m_C.Color : UnityEngine.Color.white; set { if ( Ok ) m_C.Color = value; } }
		public bool SetBaseColor { get => Ok && m_C.SetBaseColor; set { if ( Ok ) m_C.SetBaseColor = value; } }
		public float MaterialsIntensity { get => Ok ? m_C.MaterialsIntensity : 0f; set { if ( Ok ) m_C.MaterialsIntensity = value; } }

		protected override bool Invoke( string m ) => false;

		protected override bool SetField( string n, object v )
		{
			switch ( n )
			{
				case "AudioBand": if ( Ok ) m_C.AudioBand = Conv<int>( v ); return true;
				case "Delay": Delay = Conv<int>( v ); return true;
				case "SmoothingEnabled": SmoothingEnabled = Conv<bool>( v ); return true;
				case "Smoothing": Smoothing = Conv<float>( v ); return true;
				case "Invert": Invert = Conv<bool>( v ); return true;
				case "MinimumAdd": MinimumAdd = Conv<float>( v ); return true;
				case "MaximumAdd": MaximumAdd = Conv<float>( v ); return true;
				case "MinimumMultiply": MinimumMultiply = Conv<float>( v ); return true;
				case "MaximumMultiply": MaximumMultiply = Conv<float>( v ); return true;
				case "ColorMode": if ( Ok ) m_C.ColorMode = Conv<int>( v ); return true;
				case "NormalizeColors": NormalizeColors = Conv<bool>( v ); return true;
				case "Color": Color = Conv<UnityEngine.Color>( v ); return true;
				case "SetBaseColor": SetBaseColor = Conv<bool>( v ); return true;
				case "MaterialsIntensity": MaterialsIntensity = Conv<float>( v ); return true;
				default: return false;
			}
		}

		protected override object GetField( string n, out bool found )
		{
			found = true;
			switch ( n )
			{
				case "AudioBand": return Ok ? m_C.AudioBand : 0;
				case "Delay": return Delay;
				case "SmoothingEnabled": return SmoothingEnabled;
				case "Smoothing": return Smoothing;
				case "Invert": return Invert;
				case "MinimumAdd": return MinimumAdd;
				case "MaximumAdd": return MaximumAdd;
				case "MinimumMultiply": return MinimumMultiply;
				case "MaximumMultiply": return MaximumMultiply;
				case "ColorMode": return Ok ? m_C.ColorMode : -1;
				case "NormalizeColors": return NormalizeColors;
				case "Color": return Color;
				case "SetBaseColor": return SetBaseColor;
				case "MaterialsIntensity": return MaterialsIntensity;
				default: found = false; return null;
			}
		}
	}

	/// <summary>Wrapper of <see cref="LightVolumeTVGIComponent"/> (VRCLightVolumes.LightVolumeTVGI).</summary>
	public class LightVolumeTVGI : LightVolumesBehaviour
	{
		readonly LightVolumeTVGIComponent m_C;
		public LightVolumeTVGI( LightVolumeTVGIComponent c ) { m_C = c; }
		protected override Sandbox.Component Native => m_C;
		static readonly string[] s_names = { "VRCLightVolumes.LightVolumeTVGI", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		/// <summary>Source texture (a shim texture wrapping an s&amp;box texture, e.g. a video player's).</summary>
		public UnityEngine.Texture TargetRenderTexture
		{
			get => Ok && m_C.Texture != null ? new UnityEngine.Texture( m_C.Texture ) : null;
			set { if ( Ok ) m_C.Texture = value?.Native; }
		}
		public bool AntiFlickering { get => Ok && m_C.AntiFlickering; set { if ( Ok ) m_C.AntiFlickering = value; } }
		public bool ClampSampleLightness { get => Ok && m_C.ClampSampleLightness; set { if ( Ok ) m_C.ClampSampleLightness = value; } }

		protected override bool Invoke( string m ) => false;

		protected override bool SetField( string n, object v )
		{
			switch ( n )
			{
				case "TargetRenderTexture": TargetRenderTexture = v as UnityEngine.Texture; return true;
				case "AntiFlickering": AntiFlickering = Conv<bool>( v ); return true;
				case "ClampSampleLightness": ClampSampleLightness = Conv<bool>( v ); return true;
				default: return false;
			}
		}

		protected override object GetField( string n, out bool found )
		{
			found = true;
			switch ( n )
			{
				case "TargetRenderTexture": return TargetRenderTexture;
				case "AntiFlickering": return AntiFlickering;
				case "ClampSampleLightness": return ClampSampleLightness;
				default: found = false; return null;
			}
		}
	}
}
