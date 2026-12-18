using VRC2Sbox;

namespace UnityEngine
{
	public enum AudioDataLoadState { Unloaded = 0, Loading = 1, Loaded = 2, Failed = 3 }

	public class AudioClip : Object
	{
		string m_Path;
		Sandbox.SoundFile m_File;

		public AudioClip( string resourcePath ) { m_Path = resourcePath; name = SboxApi.BaseName( resourcePath ?? "AudioClip" ); }
		public AudioClip( Sandbox.SoundFile file, string resourcePath = null )
		{
			m_File = file;
			m_Path = resourcePath;
			name = SboxApi.BaseName( resourcePath ?? "AudioClip" );
		}

		/// <summary>Resource path (.vsnd) relative to Assets/.</summary>
		public string ResourcePath => m_Path;

		public Sandbox.SoundFile Native
		{
			get
			{
				if ( m_File == null && !string.IsNullOrEmpty( m_Path ) )
				{
					try { m_File = SboxApi.LoadSound( m_Path ); }
					catch ( System.Exception e ) { SboxApi.WarnOnce( "clip-" + m_Path, "AudioClip: cannot load " + m_Path + " (" + e.Message + ")" ); }
				}
				return m_File;
			}
		}

		public float length
		{
			get { try { return SboxApi.SoundDuration( Native ); } catch ( System.Exception ) { return 0f; } }
		}
		public int frequency => 44100;
		public int channels => 2;
		public int samples => (int)(length * frequency);
		public bool loadInBackground => false;
		public bool preloadAudioData => true;
		public AudioDataLoadState loadState => Native != null ? AudioDataLoadState.Loaded : AudioDataLoadState.Failed;
		public bool LoadAudioData() => Native != null;
		public bool UnloadAudioData() => true;
		public bool GetData( float[] data, int offsetSamples ) { if ( data != null ) System.Array.Clear( data, 0, data.Length ); return false; }
		public bool SetData( float[] data, int offsetSamples ) => false;
	}

	/// <summary>Unity AudioSource on top of <see cref="VrcAudioSource"/>.</summary>
	public class AudioSource : Behaviour
	{
		readonly VrcAudioSource m_Src;
		AudioClip m_Clip;

		internal AudioSource( VrcAudioSource src ) { m_Src = src; }
		public override Sandbox.Component NativeComponent => m_Src;
		public VrcAudioSource Native => m_Src;
		static readonly string[] s_names = { "UnityEngine.AudioSource", "UnityEngine.AudioBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_Src );

		public AudioClip clip
		{
			get
			{
				if ( !Ok ) return null;
				if ( m_Clip is not null && m_Clip.ResourcePath == m_Src.Clip ) return m_Clip;
				if ( string.IsNullOrEmpty( m_Src.Clip ) ) return m_Clip;
				m_Clip = new AudioClip( m_Src.Clip );
				return m_Clip;
			}
			set
			{
				if ( !Ok ) return;
				m_Clip = value;
				m_Src.SetClip( value?.Native, value?.ResourcePath );
			}
		}
		public float volume { get => Ok ? m_Src.Volume : 0f; set { if ( Ok ) m_Src.Volume = Mathf.Clamp01( value ); } }
		public float pitch { get => Ok ? m_Src.Pitch : 1f; set { if ( Ok ) m_Src.Pitch = value; } }
		public bool loop { get => Ok && m_Src.Loop; set { if ( Ok ) m_Src.Loop = value; } }
		public bool mute { get => Ok && m_Src.Mute; set { if ( Ok ) m_Src.Mute = value; } }
		public bool playOnAwake { get => Ok && m_Src.PlayOnAwake; set { if ( Ok ) m_Src.PlayOnAwake = value; } }
		public float spatialBlend { get => Ok ? m_Src.SpatialBlend : 0f; set { if ( Ok ) m_Src.SpatialBlend = Mathf.Clamp01( value ); } }
		public float minDistance { get => Ok ? m_Src.MinDistance * VrcSpace.InvMeter : 1f; set { if ( Ok ) m_Src.MinDistance = value * VrcSpace.Meter; } }
		public float maxDistance { get => Ok ? m_Src.MaxDistance * VrcSpace.InvMeter : 500f; set { if ( Ok ) m_Src.MaxDistance = value * VrcSpace.Meter; } }
		public float time { get => Ok ? m_Src.Time : 0f; set { if ( Ok ) m_Src.Time = value; } }
		public int timeSamples { get => (int)(time * 44100); set => time = value / 44100f; }
		public bool isPlaying => Ok && m_Src.IsPlaying;
		public bool isVirtual => false;
		public int priority { get; set; } = 128;
		public float dopplerLevel { get; set; } = 1f;
		public float spread { get; set; }
		public float panStereo { get; set; }
		public float reverbZoneMix { get; set; } = 1f;
		public bool bypassEffects { get; set; }
		public bool bypassListenerEffects { get; set; }
		public bool bypassReverbZones { get; set; }
		public bool ignoreListenerPause { get; set; }
		public bool ignoreListenerVolume { get; set; }
		public bool spatialize { get; set; }
		public bool spatializePostEffects { get; set; }
		public AudioRolloffMode rolloffMode { get; set; } = AudioRolloffMode.Logarithmic;

		public void Play() { if ( Ok ) m_Src.Play(); }
		public void Play( ulong delay ) { if ( Ok ) m_Src.Play( delay / 44100f ); }
		public void PlayDelayed( float delay ) { if ( Ok ) m_Src.Play( delay ); }
		public void PlayScheduled( double time ) { if ( Ok ) m_Src.Play(); }
		public void Stop() { if ( Ok ) m_Src.Stop(); }
		public void Pause() { if ( Ok ) m_Src.Pause(); }
		public void UnPause() { if ( Ok ) m_Src.UnPause(); }
		public void PlayOneShot( AudioClip clip ) => PlayOneShot( clip, 1f );
		public void PlayOneShot( AudioClip clip, float volumeScale ) { if ( Ok && clip is not null ) m_Src.PlayOneShot( clip.Native, volumeScale ); }

		public static void PlayClipAtPoint( AudioClip clip, Vector3 position ) => PlayClipAtPoint( clip, position, 1f );
		public static void PlayClipAtPoint( AudioClip clip, Vector3 position, float volume )
		{
			if ( clip is null ) return;
			try { SboxApi.PlaySound( clip.Native, VrcSpace.ToSboxPos( position ), volume, 1f ); }
			catch ( System.Exception e ) { SboxApi.WarnOnce( "playclip", "PlayClipAtPoint: " + e.Message ); }
		}

		/// <summary>Spectrum analysis not available: fills with zeros.</summary>
		public void GetSpectrumData( float[] samples, int channel, FFTWindow window ) { if ( samples != null ) System.Array.Clear( samples, 0, samples.Length ); }
		public void GetOutputData( float[] samples, int channel ) { if ( samples != null ) System.Array.Clear( samples, 0, samples.Length ); }
	}

	public class AudioListener : Behaviour
	{
		public static float volume { get; set; } = 1f;
		public static bool pause { get; set; }
		public static void GetSpectrumData( float[] samples, int channel, FFTWindow window ) { if ( samples != null ) System.Array.Clear( samples, 0, samples.Length ); }
		public static void GetOutputData( float[] samples, int channel ) { if ( samples != null ) System.Array.Clear( samples, 0, samples.Length ); }
	}
}
