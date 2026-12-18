using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	/// <summary>
	/// "Ghost" component: Unity type with no native s&box equivalent (UI, Animator, ParticleSystem…).
	/// It keeps its state (text, values…) so that script logic keeps working, without rendering.
	/// </summary>
	public interface IGhostComponent
	{
		GameObject __Owner { get; set; }
		Component __CloneGhost();
	}

	public abstract class GhostBehaviour : Behaviour, IGhostComponent
	{
		public GameObject __Owner { get; set; }
		public override Sandbox.GameObject __NativeGameObject => __Owner?.Native;
		public virtual Component __CloneGhost() => __ShallowCloneComponent();
	}

	/// <summary>Factory for ghost components by Unity type name (full or short).</summary>
	public static class GhostComponents
	{
		public static Component Create( string typeName, GameObject owner )
		{
			if ( string.IsNullOrEmpty( typeName ) ) return null;
			Component c = Make( typeName );
			if ( c is null )
			{
				int dot = typeName.LastIndexOf( '.' );
				if ( dot >= 0 ) c = MakeShort( typeName.Substring( dot + 1 ) );
			}
			if ( c is IGhostComponent g ) g.__Owner = owner;
			return c;
		}

		static Component Make( string full )
		{
			switch ( full )
			{
				case "UnityEngine.Animator": return new Animator();
				case "UnityEngine.Animation": return new Animation();
				case "UnityEngine.ParticleSystem": return new ParticleSystem();
				case "UnityEngine.LineRenderer": return new LineRenderer();
				case "UnityEngine.TrailRenderer": return new TrailRenderer();
				case "UnityEngine.Canvas": return new Canvas();
				case "UnityEngine.CanvasGroup": return new CanvasGroup();
				case "UnityEngine.RectTransform": return null; // no ghost: transform is enough
				case "UnityEngine.MeshFilter": return new MeshFilter();
				case "UnityEngine.UI.Text": return new UI.Text();
				case "UnityEngine.UI.Image": return new UI.Image();
				case "UnityEngine.UI.RawImage": return new UI.RawImage();
				case "UnityEngine.UI.Button": return new UI.Button();
				case "UnityEngine.UI.Toggle": return new UI.Toggle();
				case "UnityEngine.UI.Slider": return new UI.Slider();
				case "UnityEngine.UI.InputField": return new UI.InputField();
				case "UnityEngine.UI.Dropdown": return new UI.Dropdown();
				case "UnityEngine.UI.Scrollbar": return new UI.Scrollbar();
				case "UnityEngine.UI.ScrollRect": return new UI.ScrollRect();
				case "TMPro.TextMeshPro": return new TMPro.TextMeshPro();
				case "TMPro.TextMeshProUGUI": return new TMPro.TextMeshProUGUI();
				case "TMPro.TMP_Text": return new TMPro.TextMeshProUGUI();
				case "TMPro.TMP_InputField": return new TMPro.TMP_InputField();
				case "TMPro.TMP_Dropdown": return new TMPro.TMP_Dropdown();
				case "VRC.SDK3.Components.VRCMirrorReflection": return new VRC.SDK3.Components.VRCMirrorReflection();
				case "VRC.SDK3.Video.Components.VRCUnityVideoPlayer": return new VRC.SDK3.Video.Components.VRCUnityVideoPlayer();
				case "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer": return new VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer();
				case "VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer": return new VRC.SDK3.Video.Components.VRCUnityVideoPlayer();
				case "VRC.SDK3.Components.VRCUrlInputField": return new VRC.SDK3.Components.VRCUrlInputField();
				case "VRC.SDK3.Components.VRCUiShape": return new VRC.SDK3.Components.VRCUiShape();
				case "VRC.SDKBase.VRC_UiShape": return new VRC.SDKBase.VRC_UiShape();
			}
			return null;
		}

		static Component MakeShort( string s )
		{
			switch ( s )
			{
				case "Animator": return new Animator();
				case "Animation": return new Animation();
				case "ParticleSystem": return new ParticleSystem();
				case "LineRenderer": return new LineRenderer();
				case "TrailRenderer": return new TrailRenderer();
				case "Canvas": return new Canvas();
				case "CanvasGroup": return new CanvasGroup();
				case "Text": return new UI.Text();
				case "Image": return new UI.Image();
				case "RawImage": return new UI.RawImage();
				case "Button": return new UI.Button();
				case "Toggle": return new UI.Toggle();
				case "Slider": return new UI.Slider();
				case "InputField": return new UI.InputField();
				case "Dropdown": return new UI.Dropdown();
				case "Scrollbar": return new UI.Scrollbar();
				case "ScrollRect": return new UI.ScrollRect();
				case "TextMeshPro": return new TMPro.TextMeshPro();
				case "TextMeshProUGUI": case "TMP_Text": return new TMPro.TextMeshProUGUI();
				case "TMP_InputField": return new TMPro.TMP_InputField();
				case "TMP_Dropdown": return new TMPro.TMP_Dropdown();
				case "VRCMirrorReflection": return new VRC.SDK3.Components.VRCMirrorReflection();
				case "VRCUnityVideoPlayer": case "BaseVRCVideoPlayer": return new VRC.SDK3.Video.Components.VRCUnityVideoPlayer();
				case "VRCAVProVideoPlayer": return new VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer();
				case "VRCUrlInputField": return new VRC.SDK3.Components.VRCUrlInputField();
				case "VRCUiShape": return new VRC.SDK3.Components.VRCUiShape();
				case "VRC_UiShape": return new VRC.SDKBase.VRC_UiShape();
			}
			return null;
		}
	}

	// ------------------------------------------------------------------ Animator
	public struct AnimatorStateInfo
	{
		internal int m_Name;
		public bool IsName( string name ) => Animator.StringToHash( name ) == m_Name;
		public int fullPathHash => m_Name;
		public int shortNameHash => m_Name;
		public int nameHash => m_Name;
		public float normalizedTime => 0f;
		public float length => 0f;
		public float speed => 1f;
		public float speedMultiplier => 1f;
		public bool loop => false;
		public bool IsTag( string tag ) => false;
	}

	public class RuntimeAnimatorController : Object { }

	/// <summary>Ghost Animator: remembers parameters (no animation).</summary>
	public class Animator : GhostBehaviour
	{
		static readonly Dictionary<int, string> s_hashNames = new();
		readonly Dictionary<string, float> m_Floats = new();
		readonly Dictionary<string, int> m_Ints = new();
		readonly Dictionary<string, bool> m_Bools = new();
		int m_State;

		static readonly string[] s_names = { "UnityEngine.Animator", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public static int StringToHash( string name )
		{
			if ( name == null ) return 0;
			unchecked
			{
				int h = (int)2166136261;
				foreach ( char c in name ) h = (h ^ c) * 16777619;
				s_hashNames[h] = name;
				return h;
			}
		}
		static string N( int id ) => s_hashNames.TryGetValue( id, out var n ) ? n : "#" + id;
		void Note() => SboxApi.InfoOnce( "animator", "Animator: parameters stored, no animation played (not supported)." );

		public float speed { get; set; } = 1f;
		public bool applyRootMotion { get; set; }
		public bool fireEvents { get; set; } = true;
		public bool keepAnimatorStateOnDisable { get; set; }
		public RuntimeAnimatorController runtimeAnimatorController { get; set; }
		public bool isInitialized => true;
		public bool hasBoundPlayables => false;
		public int layerCount => 1;
		public float playbackTime { get; set; }

		public void SetFloat( string name, float value ) { Note(); m_Floats[name] = value; }
		public void SetFloat( string name, float value, float dampTime, float deltaTime ) => SetFloat( name, value );
		public void SetFloat( int id, float value ) => SetFloat( N( id ), value );
		public void SetFloat( int id, float value, float dampTime, float deltaTime ) => SetFloat( N( id ), value );
		public float GetFloat( string name ) => m_Floats.TryGetValue( name, out var v ) ? v : 0f;
		public float GetFloat( int id ) => GetFloat( N( id ) );
		public void SetInteger( string name, int value ) { Note(); m_Ints[name] = value; }
		public void SetInteger( int id, int value ) => SetInteger( N( id ), value );
		public int GetInteger( string name ) => m_Ints.TryGetValue( name, out var v ) ? v : 0;
		public int GetInteger( int id ) => GetInteger( N( id ) );
		public void SetBool( string name, bool value ) { Note(); m_Bools[name] = value; }
		public void SetBool( int id, bool value ) => SetBool( N( id ), value );
		public bool GetBool( string name ) => m_Bools.TryGetValue( name, out var v ) && v;
		public bool GetBool( int id ) => GetBool( N( id ) );
		public void SetTrigger( string name ) { Note(); m_Bools[name] = true; }
		public void SetTrigger( int id ) => SetTrigger( N( id ) );
		public void ResetTrigger( string name ) => m_Bools[name] = false;
		public void ResetTrigger( int id ) => ResetTrigger( N( id ) );
		public void Play( string stateName ) { Note(); m_State = StringToHash( stateName ); }
		public void Play( string stateName, int layer ) => Play( stateName );
		public void Play( string stateName, int layer, float normalizedTime ) => Play( stateName );
		public void Play( int stateNameHash ) { Note(); m_State = stateNameHash; }
		public void Play( int stateNameHash, int layer ) => Play( stateNameHash );
		public void Play( int stateNameHash, int layer, float normalizedTime ) => Play( stateNameHash );
		public void CrossFade( string stateName, float duration ) => Play( stateName );
		public void CrossFade( string stateName, float duration, int layer ) => Play( stateName );
		public void CrossFade( int hash, float duration ) => Play( hash );
		public void CrossFadeInFixedTime( string stateName, float duration ) => Play( stateName );
		public AnimatorStateInfo GetCurrentAnimatorStateInfo( int layerIndex ) => new AnimatorStateInfo { m_Name = m_State };
		public AnimatorStateInfo GetNextAnimatorStateInfo( int layerIndex ) => new AnimatorStateInfo { m_Name = m_State };
		public bool IsInTransition( int layerIndex ) => false;
		public float GetLayerWeight( int layerIndex ) => 1f;
		public void SetLayerWeight( int layerIndex, float weight ) { }
		public int GetLayerIndex( string layerName ) => 0;
		public string GetLayerName( int layerIndex ) => "Base Layer";
		public void Rebind() { m_Floats.Clear(); m_Ints.Clear(); m_Bools.Clear(); m_State = 0; }
		public void Update( float deltaTime ) { }
		public Transform GetBoneTransform( HumanBodyBones humanBoneId ) => null;
		public override Component __CloneGhost()
		{
			var a = new Animator();
			foreach ( var kv in m_Floats ) a.m_Floats[kv.Key] = kv.Value;
			foreach ( var kv in m_Ints ) a.m_Ints[kv.Key] = kv.Value;
			foreach ( var kv in m_Bools ) a.m_Bools[kv.Key] = kv.Value;
			a.m_State = m_State;
			a.speed = speed;
			return a;
		}
	}

	public class Animation : GhostBehaviour
	{
		bool m_Playing;
		public bool isPlaying => m_Playing;
		public bool playAutomatically { get; set; } = true;
		public bool Play() { m_Playing = false; SboxApi.InfoOnce( "animation", "Animation (legacy) is not supported." ); return true; }
		public bool Play( string animation ) => Play();
		public void Stop() => m_Playing = false;
		public void Stop( string name ) => m_Playing = false;
		public void Rewind() { }
		public bool IsPlaying( string name ) => false;
		public void CrossFade( string animation ) => Play();
	}

	// ------------------------------------------------------------------ ParticleSystem
	public class ParticleSystem : GhostBehaviour
	{
		bool m_Playing, m_Paused;
		float m_Time;

		public struct MinMaxCurve
		{
			public float constant { get; set; }
			public float constantMin { get; set; }
			public float constantMax { get; set; }
			public float curveMultiplier { get; set; }
			public MinMaxCurve( float constant ) { this.constant = constant; constantMin = constant; constantMax = constant; curveMultiplier = 1f; }
			public MinMaxCurve( float min, float max ) { constant = max; constantMin = min; constantMax = max; curveMultiplier = 1f; }
			public static implicit operator MinMaxCurve( float constant ) => new MinMaxCurve( constant );
			public float Evaluate( float time ) => constant;
		}
		public struct MinMaxGradient
		{
			public Color color { get; set; }
			public Color colorMin { get; set; }
			public Color colorMax { get; set; }
			public MinMaxGradient( Color color ) { this.color = color; colorMin = color; colorMax = color; }
			public MinMaxGradient( Color min, Color max ) { color = max; colorMin = min; colorMax = max; }
			public static implicit operator MinMaxGradient( Color color ) => new MinMaxGradient( color );
			public Color Evaluate( float time ) => color;
		}
		public class MainModule
		{
			public float duration { get; set; } = 5f;
			public bool loop { get; set; } = true;
			public bool playOnAwake { get; set; } = true;
			public MinMaxCurve startDelay { get; set; }
			public MinMaxCurve startLifetime { get; set; } = 5f;
			public MinMaxCurve startSpeed { get; set; } = 5f;
			public MinMaxCurve startSize { get; set; } = 1f;
			public MinMaxCurve startRotation { get; set; }
			public MinMaxCurve gravityModifier { get; set; }
			public MinMaxGradient startColor { get; set; } = Color.white;
			public float simulationSpeed { get; set; } = 1f;
			public int maxParticles { get; set; } = 1000;
			public bool prewarm { get; set; }
		}
		public class EmissionModule
		{
			public bool enabled { get; set; } = true;
			public MinMaxCurve rateOverTime { get; set; } = 10f;
			public MinMaxCurve rateOverDistance { get; set; }
			public float rateOverTimeMultiplier { get; set; } = 1f;
		}
		public class ShapeModule
		{
			public bool enabled { get; set; } = true;
			public float radius { get; set; } = 1f;
			public float angle { get; set; } = 25f;
		}
		public struct EmitParams
		{
			public Vector3 position { get; set; }
			public Vector3 velocity { get; set; }
			public Color32 startColor { get; set; }
			public float startSize { get; set; }
			public float startLifetime { get; set; }
		}

		readonly MainModule m_Main = new();
		readonly EmissionModule m_Emission = new();
		readonly ShapeModule m_Shape = new();
		public MainModule main => m_Main;
		public EmissionModule emission => m_Emission;
		public ShapeModule shape => m_Shape;

		void Note() => SboxApi.InfoOnce( "particles", "ParticleSystem: no particle rendering (not supported), state stored." );
		public bool isPlaying => m_Playing && !m_Paused;
		public bool isEmitting => m_Playing && !m_Paused && m_Emission.enabled;
		public bool isStopped => !m_Playing;
		public bool isPaused => m_Paused;
		public int particleCount => 0;
		public float time { get => m_Time; set => m_Time = value; }
		public float totalTime => m_Time;
		public void Play() { Note(); m_Playing = true; m_Paused = false; }
		public void Play( bool withChildren ) => Play();
		public void Stop() { m_Playing = false; m_Paused = false; }
		public void Stop( bool withChildren ) => Stop();
		public void Stop( bool withChildren, ParticleSystemStopBehavior stopBehavior ) => Stop();
		public void Pause() => m_Paused = true;
		public void Pause( bool withChildren ) => Pause();
		public void Clear() { }
		public void Clear( bool withChildren ) { }
		public void Emit( int count ) => Note();
		public void Emit( EmitParams emitParams, int count ) => Note();
		public void Simulate( float t ) => m_Time += t;
		public void Simulate( float t, bool withChildren ) => Simulate( t );
		public void Simulate( float t, bool withChildren, bool restart ) => Simulate( t );
		public bool IsAlive() => m_Playing;
		public bool IsAlive( bool withChildren ) => m_Playing;
	}

	// ------------------------------------------------------------------ Ghost renderers
	public class LineRenderer : Renderer, IGhostComponent
	{
		Vector3[] m_Positions = new Vector3[2];
		public LineRenderer() : base( null ) { }
		public GameObject __Owner { get; set; }
		public override Sandbox.GameObject __NativeGameObject => __Owner?.Native;
		public Component __CloneGhost() { var l = new LineRenderer(); l.SetPositions( m_Positions ); l.startWidth = startWidth; l.endWidth = endWidth; return l; }

		public int positionCount { get => m_Positions.Length; set { var n = new Vector3[System.Math.Max( 0, value )]; System.Array.Copy( m_Positions, n, System.Math.Min( n.Length, m_Positions.Length ) ); m_Positions = n; } }
		public bool useWorldSpace { get; set; } = true;
		public bool loop { get; set; }
		public float startWidth { get; set; } = 1f;
		public float endWidth { get; set; } = 1f;
		public float widthMultiplier { get; set; } = 1f;
		public Color startColor { get; set; } = Color.white;
		public Color endColor { get; set; } = Color.white;
		public void SetPosition( int index, Vector3 position ) { if ( index >= 0 && index < m_Positions.Length ) m_Positions[index] = position; }
		public Vector3 GetPosition( int index ) => index >= 0 && index < m_Positions.Length ? m_Positions[index] : Vector3.zero;
		public void SetPositions( Vector3[] positions ) { if ( positions != null ) m_Positions = (Vector3[])positions.Clone(); }
		public int GetPositions( Vector3[] positions ) { int n = System.Math.Min( positions.Length, m_Positions.Length ); System.Array.Copy( m_Positions, positions, n ); return n; }
	}

	public class TrailRenderer : Renderer, IGhostComponent
	{
		public TrailRenderer() : base( null ) { }
		public GameObject __Owner { get; set; }
		public override Sandbox.GameObject __NativeGameObject => __Owner?.Native;
		public Component __CloneGhost() => new TrailRenderer { time = time, emitting = emitting };
		public float time { get; set; } = 5f;
		public bool emitting { get; set; } = true;
		public float startWidth { get; set; } = 1f;
		public float endWidth { get; set; } = 1f;
		public Color startColor { get; set; } = Color.white;
		public Color endColor { get; set; } = Color.white;
		public void Clear() { }
	}

	// ------------------------------------------------------------------ Canvas
	public enum RenderMode { ScreenSpaceOverlay = 0, ScreenSpaceCamera = 1, WorldSpace = 2 }
	public class Canvas : GhostBehaviour
	{
		public RenderMode renderMode { get; set; } = RenderMode.WorldSpace;
		public Camera worldCamera { get; set; }
		public float scaleFactor { get; set; } = 1f;
		public int sortingOrder { get; set; }
		public static void ForceUpdateCanvases() { }
	}
	public class CanvasGroup : GhostBehaviour
	{
		public float alpha { get; set; } = 1f;
		public bool interactable { get; set; } = true;
		public bool blocksRaycasts { get; set; } = true;
		public bool ignoreParentGroups { get; set; }
	}
	public class Font : Object
	{
		public Font() { }
		public Font( string name ) { this.name = name; }
	}
}

namespace UnityEngine.Events
{
	public delegate void UnityAction();
	public delegate void UnityAction<T0>( T0 arg0 );

	public class UnityEvent
	{
		readonly System.Collections.Generic.List<UnityAction> m_Calls = new();
		public void AddListener( UnityAction call ) { if ( call != null ) m_Calls.Add( call ); }
		public void RemoveListener( UnityAction call ) => m_Calls.Remove( call );
		public void RemoveAllListeners() => m_Calls.Clear();
		public void Invoke() { foreach ( var c in m_Calls.ToArray() ) c(); }
	}
	public class UnityEvent<T0>
	{
		readonly System.Collections.Generic.List<UnityAction<T0>> m_Calls = new();
		public void AddListener( UnityAction<T0> call ) { if ( call != null ) m_Calls.Add( call ); }
		public void RemoveListener( UnityAction<T0> call ) => m_Calls.Remove( call );
		public void RemoveAllListeners() => m_Calls.Clear();
		public void Invoke( T0 arg0 ) { foreach ( var c in m_Calls.ToArray() ) c( arg0 ); }
	}
}

namespace UnityEngine.UI
{
	using UnityEngine.Events;

	public abstract class Graphic : GhostBehaviour
	{
		public virtual Color color { get; set; } = Color.white;
		public bool raycastTarget { get; set; } = true;
		public virtual Material material { get; set; }
		public void SetAllDirty() { }
		public void CrossFadeColor( Color targetColor, float duration, bool ignoreTimeScale, bool useAlpha ) => color = targetColor;
		public void CrossFadeAlpha( float alpha, float duration, bool ignoreTimeScale ) { var c = color; c.a = alpha; color = c; }
		public bool IsActive() => enabled && gameObject is not null && gameObject.activeInHierarchy;
	}
	public abstract class MaskableGraphic : Graphic
	{
		public bool maskable { get; set; } = true;
	}

	public class Text : MaskableGraphic
	{
		public virtual string text { get; set; } = "";
		public Font font { get; set; }
		public int fontSize { get; set; } = 14;
		public FontStyle fontStyle { get; set; }
		public TextAnchor alignment { get; set; }
		public bool supportRichText { get; set; } = true;
		public bool resizeTextForBestFit { get; set; }
		public float lineSpacing { get; set; } = 1f;
		public float preferredWidth => text.Length * fontSize * 0.5f;
		public float preferredHeight => fontSize;
	}
	public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }

	public class Image : MaskableGraphic
	{
		public enum Type { Simple, Sliced, Tiled, Filled }
		public Sprite sprite { get; set; }
		public Sprite overrideSprite { get; set; }
		public Type type { get; set; }
		public float fillAmount { get; set; } = 1f;
		public bool preserveAspect { get; set; }
		public bool fillClockwise { get; set; } = true;
	}
	public class RawImage : MaskableGraphic
	{
		public Texture texture { get; set; }
		public Rect uvRect { get; set; } = new Rect( 0, 0, 1, 1 );
	}

	public class Selectable : GhostBehaviour
	{
		public bool interactable { get; set; } = true;
		public Graphic targetGraphic { get; set; }
		public bool IsInteractable() => interactable && enabled;
		public void Select() { }
		public bool IsActive() => enabled && gameObject is not null && gameObject.activeInHierarchy;
		public Image image { get => targetGraphic as Image; set => targetGraphic = value; }
		public ColorBlock colors { get; set; } = ColorBlock.defaultColorBlock;
	}
	public class Button : Selectable
	{
		public class ButtonClickedEvent : UnityEvent { }
		public ButtonClickedEvent onClick { get; set; } = new ButtonClickedEvent();
	}
	public class Toggle : Selectable
	{
		public class ToggleEvent : UnityEvent<bool> { }
		bool m_IsOn;
		public ToggleEvent onValueChanged { get; set; } = new ToggleEvent();
		public bool isOn { get => m_IsOn; set { if ( m_IsOn == value ) return; m_IsOn = value; onValueChanged.Invoke( value ); } }
		public void SetIsOnWithoutNotify( bool value ) => m_IsOn = value;
		public Graphic graphic { get; set; }
		public ToggleGroup group { get; set; }
	}
	public class ToggleGroup : GhostBehaviour
	{
		public bool allowSwitchOff { get; set; }
		public void SetAllTogglesOff() { }
		public bool AnyTogglesOn() => false;
	}
	public class Slider : Selectable
	{
		public class SliderEvent : UnityEvent<float> { }
		float m_Value;
		public SliderEvent onValueChanged { get; set; } = new SliderEvent();
		public float minValue { get; set; } = 0f;
		public float maxValue { get; set; } = 1f;
		public bool wholeNumbers { get; set; }
		float Clamp( float v ) { v = Mathf.Clamp( v, minValue, maxValue ); return wholeNumbers ? Mathf.Round( v ) : v; }
		public float value { get => m_Value; set { float v = Clamp( value ); if ( v == m_Value ) return; m_Value = v; onValueChanged.Invoke( v ); } }
		public void SetValueWithoutNotify( float input ) => m_Value = Clamp( input );
		public RectTransform handleRect { get; set; }
		public RectTransform fillRect { get; set; }
		public float normalizedValue
		{
			get => Mathf.Approximately( minValue, maxValue ) ? 0f : Mathf.InverseLerp( minValue, maxValue, value );
			set => this.value = Mathf.Lerp( minValue, maxValue, value );
		}
	}
	public class Scrollbar : Selectable
	{
		public float value { get; set; }
		public float size { get; set; } = 0.2f;
		public int numberOfSteps { get; set; }
		public void SetValueWithoutNotify( float input ) => value = input;
	}
	public class ScrollRect : GhostBehaviour
	{
		public Vector2 normalizedPosition { get; set; }
		public float horizontalNormalizedPosition { get; set; }
		public float verticalNormalizedPosition { get; set; } = 1f;
		public Vector2 velocity { get; set; }
		public void StopMovement() { }
		public RectTransform content { get; set; }
		public RectTransform viewport { get; set; }
		public Scrollbar verticalScrollbar { get; set; }
		public Scrollbar horizontalScrollbar { get; set; }
		public bool horizontal { get; set; } = true;
		public bool vertical { get; set; } = true;
	}
	public class InputField : Selectable
	{
		public class SubmitEvent : UnityEvent<string> { }
		public class OnChangeEvent : UnityEvent<string> { }
		string m_Text = "";
		public string text { get => m_Text; set { m_Text = value ?? ""; onValueChanged.Invoke( m_Text ); } }
		public void SetTextWithoutNotify( string input ) => m_Text = input ?? "";
		public OnChangeEvent onValueChanged { get; set; } = new OnChangeEvent();
		public SubmitEvent onEndEdit { get; set; } = new SubmitEvent();
		public int characterLimit { get; set; }
		public Graphic placeholder { get; set; }
		public Text textComponent { get; set; }
		public bool isFocused => false;
		public bool readOnly { get; set; }
		public void ActivateInputField() { }
		public void DeactivateInputField() { }
	}
	public class Dropdown : Selectable
	{
		public class OptionData
		{
			public string text { get; set; }
			public Sprite image { get; set; }
			public OptionData() { }
			public OptionData( string text ) { this.text = text; }
		}
		public class DropdownEvent : UnityEvent<int> { }
		int m_Value;
		public System.Collections.Generic.List<OptionData> options { get; set; } = new();
		public DropdownEvent onValueChanged { get; set; } = new DropdownEvent();
		public int value { get => m_Value; set { if ( m_Value == value ) return; m_Value = value; onValueChanged.Invoke( value ); } }
		public void SetValueWithoutNotify( int input ) => m_Value = input;
		public void RefreshShownValue() { }
		public void ClearOptions() => options.Clear();
		public void AddOptions( System.Collections.Generic.List<string> opts ) { foreach ( var o in opts ) options.Add( new OptionData( o ) ); }
		public Text captionText { get; set; }
		public Text itemText { get; set; }
		public RectTransform template { get; set; }
		public void Show() { }
		public void Hide() { }
	}
}

namespace TMPro
{
	using UnityEngine;
	using UnityEngine.Events;

	public enum TextAlignmentOptions { TopLeft = 257, Top = 258, TopRight = 260, Left = 513, Center = 514, Right = 516, BottomLeft = 1025, Bottom = 1026, BottomRight = 1028, Justified = 520 }
	public enum FontStyles { Normal = 0, Bold = 1, Italic = 2, Underline = 4, LowerCase = 8, UpperCase = 16, SmallCaps = 32, Strikethrough = 64 }

	public abstract class TMP_Text : UnityEngine.UI.MaskableGraphic
	{
		public virtual string text { get; set; } = "";
		public float fontSize { get; set; } = 36f;
		public bool enableAutoSizing { get; set; }
		public TextAlignmentOptions alignment { get; set; } = TextAlignmentOptions.TopLeft;
		public FontStyles fontStyle { get; set; }
		public bool richText { get; set; } = true;
		public bool enableWordWrapping { get; set; } = true;
		public int maxVisibleCharacters { get; set; } = 99999;
		public Color faceColor { get => color; set => color = value; }
		public float alpha { get => color.a; set { var c = color; c.a = value; color = c; } }
		public void SetText( string sourceText ) => text = sourceText;
		public void SetText( string sourceText, float arg0 ) => text = string.Format( sourceText, arg0 );
		public void SetText( string sourceText, float arg0, float arg1 ) => text = string.Format( sourceText, arg0, arg1 );
		public void ForceMeshUpdate() { }
		public string GetParsedText() => text;
	}
	public class TextMeshPro : TMP_Text { }
	public class TextMeshProUGUI : TMP_Text { }

	public class TMP_InputField : UnityEngine.UI.Selectable
	{
		public class OnChangeEvent : UnityEvent<string> { }
		string m_Text = "";
		public string text { get => m_Text; set { m_Text = value ?? ""; onValueChanged.Invoke( m_Text ); } }
		public void SetTextWithoutNotify( string input ) => m_Text = input ?? "";
		public OnChangeEvent onValueChanged { get; set; } = new OnChangeEvent();
		public OnChangeEvent onEndEdit { get; set; } = new OnChangeEvent();
		public OnChangeEvent onSubmit { get; set; } = new OnChangeEvent();
		public int characterLimit { get; set; }
		public TMP_Text textComponent { get; set; }
		public bool isFocused => false;
		public bool readOnly { get; set; }
		public void ActivateInputField() { }
		public void DeactivateInputField() { }
	}
	public class TMP_Dropdown : UnityEngine.UI.Selectable
	{
		public class OptionData
		{
			public string text { get; set; }
			public OptionData() { }
			public OptionData( string text ) { this.text = text; }
		}
		public class DropdownEvent : UnityEvent<int> { }
		int m_Value;
		public System.Collections.Generic.List<OptionData> options { get; set; } = new();
		public DropdownEvent onValueChanged { get; set; } = new DropdownEvent();
		public int value { get => m_Value; set { if ( m_Value == value ) return; m_Value = value; onValueChanged.Invoke( value ); } }
		public void SetValueWithoutNotify( int input ) => m_Value = input;
		public void RefreshShownValue() { }
		public void ClearOptions() => options.Clear();
		public void AddOptions( System.Collections.Generic.List<string> opts ) { foreach ( var o in opts ) options.Add( new OptionData( o ) ); }
		public TMP_Text captionText { get; set; }
		public TMP_Text itemText { get; set; }
		public UnityEngine.RectTransform template { get; set; }
		public void Show() { }
		public void Hide() { }
	}
}
