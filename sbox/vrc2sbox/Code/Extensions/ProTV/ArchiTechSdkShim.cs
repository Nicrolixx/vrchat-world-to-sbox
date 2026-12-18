// Inspector-only attributes of the ArchiTech SDK (dev.architech.sdk, used by ProTV 3.x — SPEC §9.11).
// Their sources use UnityEditor / System.Reflection, so they are not transpiled. They are declared in the GLOBAL
// namespace on purpose: transpiled code lives in VrcConverted.<world>.ArchiTech.*, and C# name lookup always reaches
// the global namespace, whatever the world namespace is.

[System.AttributeUsage( System.AttributeTargets.All, AllowMultiple = true )]
public class I18nTooltipAttribute : UnityEngine.TooltipAttribute
{
	public readonly UnityEngine.SystemLanguage lang;
	public I18nTooltipAttribute( string tooltip ) : base( tooltip ) { lang = UnityEngine.SystemLanguage.English; }
	public I18nTooltipAttribute( UnityEngine.SystemLanguage lang, string tooltip ) : base( tooltip ) { this.lang = lang; }
}

[System.AttributeUsage( System.AttributeTargets.All, AllowMultiple = true )]
public class I18nInspectorNameAttribute : System.Attribute
{
	public readonly UnityEngine.SystemLanguage lang;
	public readonly string displayName;
	public I18nInspectorNameAttribute( string displayName ) { lang = UnityEngine.SystemLanguage.English; this.displayName = displayName; }
	public I18nInspectorNameAttribute( UnityEngine.SystemLanguage lang, string displayName ) { this.lang = lang; this.displayName = displayName; }
}
