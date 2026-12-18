
// Extra Unity UI / asset types used by UdonSharp video-player packages (ProTV, USharpVideo — SPEC §9.11).
// Like the other UI ghosts they keep state so script logic keeps working; nothing is rendered.

namespace UnityEngine
{
	/// <summary>
	/// RectTransform. Every shim GameObject's transform is a RectTransform (GameObject.transform), so the Unity casts
	/// <c>(RectTransform)transform</c>, <c>GetComponent&lt;RectTransform&gt;()</c> and <c>RectTransform[]</c> → <c>Transform[]</c>
	/// work everywhere. Layout values are stored only (uGUI is not rendered; SPEC §9.11).
	/// </summary>
	public class RectTransform : Transform
	{
		public enum Axis { Horizontal = 0, Vertical = 1 }
		public enum Edge { Left = 0, Right = 1, Top = 2, Bottom = 3 }

		internal RectTransform( GameObject owner ) : base( owner ) { }

		static readonly string[] s_names = { "UnityEngine.Transform", "UnityEngine.RectTransform", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public Vector2 anchorMin { get; set; } = new Vector2( 0.5f, 0.5f );
		public Vector2 anchorMax { get; set; } = new Vector2( 0.5f, 0.5f );
		public Vector2 pivot { get; set; } = new Vector2( 0.5f, 0.5f );
		public Vector2 sizeDelta { get; set; } = new Vector2( 100f, 100f );
		public Vector2 anchoredPosition { get; set; }
		public Vector3 anchoredPosition3D { get => new Vector3( anchoredPosition.x, anchoredPosition.y, 0f ); set => anchoredPosition = new Vector2( value.x, value.y ); }
		public Vector2 offsetMin { get; set; }
		public Vector2 offsetMax { get; set; }
		public Rect rect => new Rect( -pivot.x * sizeDelta.x, -pivot.y * sizeDelta.y, sizeDelta.x, sizeDelta.y );
		public void SetSizeWithCurrentAnchors( Axis axis, float size )
		{
			var s = sizeDelta;
			if ( axis == Axis.Horizontal ) s.x = size; else s.y = size;
			sizeDelta = s;
		}
		public void SetInsetAndSizeFromParentEdge( Edge edge, float inset, float size ) => SetSizeWithCurrentAnchors( edge == Edge.Left || edge == Edge.Right ? Axis.Horizontal : Axis.Vertical, size );
		public void GetWorldCorners( Vector3[] fourCornersArray )
		{
			if ( fourCornersArray == null || fourCornersArray.Length < 4 ) return;
			var p = position;
			for ( int i = 0; i < 4; i++ ) fourCornersArray[i] = p;
		}
		public void GetLocalCorners( Vector3[] fourCornersArray ) => GetWorldCorners( fourCornersArray );
		public void ForceUpdateRectTransforms() { }
	}

	public static class RectTransformUtility
	{
		public static bool RectangleContainsScreenPoint( RectTransform rect, Vector2 screenPoint ) => false;
		public static bool RectangleContainsScreenPoint( RectTransform rect, Vector2 screenPoint, Camera cam ) => false;
		public static bool ScreenPointToLocalPointInRectangle( RectTransform rect, Vector2 screenPoint, Camera cam, out Vector2 localPoint ) { localPoint = Vector2.zero; return false; }
	}

	/// <summary>Text asset (editor import sources in packages): empty at runtime.</summary>
	public class TextAsset : Object
	{
		public TextAsset() { }
		public TextAsset( string text ) { this.text = text; }
		public string text { get; } = "";
		public byte[] bytes => System.Text.Encoding.UTF8.GetBytes( text ?? "" );
		public override string ToString() => text;
	}

	public class ScriptableObject : Object
	{
		public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
	}

	public enum CustomRenderTextureUpdateMode { OnLoad = 0, Realtime = 1, OnDemand = 2 }

	/// <summary>Custom render texture: no shader update in s&amp;box (size only).</summary>
	public class CustomRenderTexture : RenderTexture
	{
		public CustomRenderTexture( int width, int height ) : base( width, height, 0 ) { }
		public Material material { get; set; }
		public Texture initializationTexture { get; set; }
		public CustomRenderTextureUpdateMode updateMode { get; set; }
		public CustomRenderTextureUpdateMode initializationMode { get; set; }
		public void Update() { }
		public void Update( int count ) { }
		public void Initialize() { }
	}

	public enum SystemLanguage
	{
		Afrikaans = 0, Arabic = 1, Basque = 2, Belarusian = 3, Bulgarian = 4, Catalan = 5, Chinese = 6, Czech = 7, Danish = 8, Dutch = 9,
		English = 10, Estonian = 11, Faroese = 12, Finnish = 13, French = 14, German = 15, Greek = 16, Hebrew = 17, Hungarian = 18,
		Icelandic = 19, Indonesian = 20, Italian = 21, Japanese = 22, Korean = 23, Latvian = 24, Lithuanian = 25, Norwegian = 26,
		Polish = 27, Portuguese = 28, Romanian = 29, Russian = 30, SerboCroatian = 31, Slovak = 32, Slovenian = 33, Spanish = 34,
		Swedish = 35, Thai = 36, Turkish = 37, Ukrainian = 38, Vietnamese = 39, ChineseSimplified = 40, ChineseTraditional = 41,
		Hindi = 42, Unknown = 43
	}
}

namespace UnityEngine.UI
{
	public struct ColorBlock
	{
		public Color normalColor { get; set; }
		public Color highlightedColor { get; set; }
		public Color pressedColor { get; set; }
		public Color selectedColor { get; set; }
		public Color disabledColor { get; set; }
		public float colorMultiplier { get; set; }
		public float fadeDuration { get; set; }
		public static ColorBlock defaultColorBlock => new ColorBlock
		{
			normalColor = Color.white, highlightedColor = Color.white, pressedColor = Color.white, selectedColor = Color.white,
			disabledColor = Color.white, colorMultiplier = 1f, fadeDuration = 0.1f
		};
	}
}

namespace JetBrains.Annotations
{
	// ReSharper annotations used by packages (no-op). Declared here so transpiled code compiles in s&box.
	[System.AttributeUsage( System.AttributeTargets.All, AllowMultiple = false, Inherited = false )]
	public sealed class PublicAPIAttribute : System.Attribute
	{
		public PublicAPIAttribute() { }
		public PublicAPIAttribute( string comment ) { }
	}
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class NotNullAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class CanBeNullAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class ItemNotNullAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class ItemCanBeNullAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class PureAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )]
	public sealed class UsedImplicitlyAttribute : System.Attribute
	{
		public UsedImplicitlyAttribute() { }
		public UsedImplicitlyAttribute( ImplicitUseKindFlags useKindFlags ) { }
		public UsedImplicitlyAttribute( ImplicitUseTargetFlags targetFlags ) { }
		public UsedImplicitlyAttribute( ImplicitUseKindFlags useKindFlags, ImplicitUseTargetFlags targetFlags ) { }
	}
	[System.AttributeUsage( System.AttributeTargets.All )] public sealed class MeansImplicitUseAttribute : System.Attribute { }
	[System.AttributeUsage( System.AttributeTargets.All )]
	public sealed class StringFormatMethodAttribute : System.Attribute { public StringFormatMethodAttribute( string formatParameterName ) { } }
	[System.Flags] public enum ImplicitUseKindFlags { Default = 7, Access = 1, Assign = 2, InstantiatedWithFixedConstructorSignature = 4, InstantiatedNoFixedConstructorSignature = 8 }
	[System.Flags] public enum ImplicitUseTargetFlags { Default = 1, Itself = 1, Members = 2, WithInheritors = 4, WithMembers = 3 }
}
