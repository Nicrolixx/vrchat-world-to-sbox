// No-op Unity attributes (present so that UdonSharp source code compiles as is).
namespace UnityEngine
{
	[System.AttributeUsage( System.AttributeTargets.Field, AllowMultiple = false )]
	public sealed class SerializeField : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Field, AllowMultiple = false )]
	public sealed class SerializeReference : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Field, AllowMultiple = false )]
	public sealed class HideInInspector : System.Attribute { }

	public abstract class PropertyAttribute : System.Attribute
	{
		public int order { get; set; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = true )]
	public class HeaderAttribute : PropertyAttribute
	{
		public readonly string header;
		public HeaderAttribute( string header ) { this.header = header; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field | System.AttributeTargets.Property | System.AttributeTargets.Class | System.AttributeTargets.Struct | System.AttributeTargets.Method, Inherited = true, AllowMultiple = false )]
	public class TooltipAttribute : PropertyAttribute
	{
		public readonly string tooltip;
		public TooltipAttribute( string tooltip ) { this.tooltip = tooltip; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class RangeAttribute : PropertyAttribute
	{
		public readonly float min;
		public readonly float max;
		public RangeAttribute( float min, float max ) { this.min = min; this.max = max; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class MinAttribute : PropertyAttribute
	{
		public readonly float min;
		public MinAttribute( float min ) { this.min = min; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field | System.AttributeTargets.Class | System.AttributeTargets.Struct, Inherited = true, AllowMultiple = true )]
	public class SpaceAttribute : PropertyAttribute
	{
		public readonly float height;
		public SpaceAttribute() { height = 8; }
		public SpaceAttribute( float height ) { this.height = height; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class TextAreaAttribute : PropertyAttribute
	{
		public readonly int minLines;
		public readonly int maxLines;
		public TextAreaAttribute() { minLines = 3; maxLines = 3; }
		public TextAreaAttribute( int minLines, int maxLines ) { this.minLines = minLines; this.maxLines = maxLines; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class MultilineAttribute : PropertyAttribute
	{
		public readonly int lines;
		public MultilineAttribute() { lines = 3; }
		public MultilineAttribute( int lines ) { this.lines = lines; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class ColorUsageAttribute : PropertyAttribute
	{
		public readonly bool showAlpha = true;
		public readonly bool hdr = false;
		public ColorUsageAttribute( bool showAlpha ) { this.showAlpha = showAlpha; }
		public ColorUsageAttribute( bool showAlpha, bool hdr ) { this.showAlpha = showAlpha; this.hdr = hdr; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class DelayedAttribute : PropertyAttribute { }

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class NonReorderableAttribute : PropertyAttribute { }

	[System.AttributeUsage( System.AttributeTargets.Field, Inherited = true, AllowMultiple = false )]
	public sealed class InspectorNameAttribute : PropertyAttribute
	{
		public readonly string displayName;
		public InspectorNameAttribute( string displayName ) { this.displayName = displayName; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = true, Inherited = true )]
	public sealed class RequireComponent : System.Attribute
	{
		public System.Type m_Type0, m_Type1, m_Type2;
		public RequireComponent( System.Type requiredComponent ) { m_Type0 = requiredComponent; }
		public RequireComponent( System.Type requiredComponent, System.Type requiredComponent2 ) { m_Type0 = requiredComponent; m_Type1 = requiredComponent2; }
		public RequireComponent( System.Type requiredComponent, System.Type requiredComponent2, System.Type requiredComponent3 ) { m_Type0 = requiredComponent; m_Type1 = requiredComponent2; m_Type2 = requiredComponent3; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
	public sealed class AddComponentMenu : System.Attribute
	{
		public AddComponentMenu( string menuName ) { componentMenu = menuName; }
		public AddComponentMenu( string menuName, int order ) { componentMenu = menuName; componentOrder = order; }
		public string componentMenu { get; }
		public int componentOrder { get; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
	public class DefaultExecutionOrder : System.Attribute
	{
		public DefaultExecutionOrder( int order ) { this.order = order; }
		public int order { get; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, Inherited = false )]
	public sealed class DisallowMultipleComponent : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Class, Inherited = false )]
	public sealed class ExecuteInEditMode : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Class, Inherited = false )]
	public sealed class ExecuteAlways : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Class, Inherited = true )]
	public sealed class SelectionBaseAttribute : System.Attribute { }

	[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = false )]
	public sealed class HelpURLAttribute : System.Attribute
	{
		public HelpURLAttribute( string url ) { URL = url; }
		public string URL { get; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = false )]
	public sealed class IconAttribute : System.Attribute
	{
		public IconAttribute( string path ) { this.path = path; }
		public string path { get; }
	}

	[System.AttributeUsage( System.AttributeTargets.Method, AllowMultiple = true )]
	public sealed class ContextMenu : System.Attribute
	{
		public readonly string menuItem;
		public ContextMenu( string itemName ) { menuItem = itemName; }
		public ContextMenu( string itemName, bool isValidateFunction ) { menuItem = itemName; }
		public ContextMenu( string itemName, bool isValidateFunction, int priority ) { menuItem = itemName; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field, AllowMultiple = true )]
	public sealed class ContextMenuItemAttribute : PropertyAttribute
	{
		public readonly string name;
		public readonly string function;
		public ContextMenuItemAttribute( string name, string function ) { this.name = name; this.function = function; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class | System.AttributeTargets.Struct | System.AttributeTargets.Enum | System.AttributeTargets.Interface | System.AttributeTargets.Method | System.AttributeTargets.Property | System.AttributeTargets.Field, Inherited = false )]
	public sealed class RuntimeInitializeOnLoadMethodAttribute : System.Attribute
	{
		public RuntimeInitializeOnLoadMethodAttribute() { }
		public RuntimeInitializeOnLoadMethodAttribute( RuntimeInitializeLoadType loadType ) { }
	}
	public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
}

namespace UnityEngine.Serialization
{
	[System.AttributeUsage( System.AttributeTargets.Field, AllowMultiple = true, Inherited = false )]
	public class FormerlySerializedAsAttribute : System.Attribute
	{
		public FormerlySerializedAsAttribute( string oldName ) { this.oldName = oldName; }
		public string oldName { get; }
	}
}

namespace UnityEngine.Scripting
{
	[System.AttributeUsage( System.AttributeTargets.All, Inherited = false )]
	public class PreserveAttribute : System.Attribute { }
}
