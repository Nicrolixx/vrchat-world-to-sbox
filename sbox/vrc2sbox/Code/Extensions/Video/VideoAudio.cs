using System;
using System.Collections.Generic;

// Video audio (SPEC §9.10): each player routes Sandbox.VideoPlayer's sound to its own child Mixer, whose AudioProcessor
// (VideoAudioTap) copies the mixed samples into a ring buffer without changing them. AudioLink reads that buffer through
// IAudioLinkInput when its audio source is one of the player's speakers, so AudioLink reacts to videos.

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>
	/// Pass-through processor that records the last samples of channels 0 (left) and 1 (right) of its mixer.
	/// Runs on the audio mixing thread: single writer per channel, lock-free ring; the reader tolerates tearing (visuals only).
	/// </summary>
	public sealed class VideoAudioTap : Sandbox.Audio.AudioProcessor
	{
		public const int Size = 16384;   // power of two, ~0.37 s at 44.1 kHz
		const int Mask = Size - 1;

		readonly float[] m_L = new float[Size];
		readonly float[] m_R = new float[Size];
		long m_WriteL, m_WriteR;         // total samples written (indexed through Mask)
		long m_LastSeen;
		float m_LastAdvance;

		/// <summary>Samples per second of the mixer (s&amp;box mixes at 44.1 kHz).</summary>
		// s&box API: verify — Sandbox.Audio.AudioEngine is internal; AudioEngine.SamplingRate = 44100.
		public float SampleRate { get; set; } = 44100f;

		/// <summary>Gain applied when reading (1 / the voice volume, so AudioLink sees the source level like Unity's GetOutputData + AudioLink's 1/_SourceVolume).</summary>
		public float ReadGain { get; set; } = 1f;

		// s&box API: verify — AudioProcessor.ProcessSingleChannel( AudioChannel, Span<float> ) is the public per-channel hook
		// (protected virtual); the default Process copies input to output first, so not writing keeps the audio unchanged.
		protected override void ProcessSingleChannel( Sandbox.Audio.AudioChannel channel, Span<float> input )
		{
			int c = channel.Get();
			if ( c == 0 )
			{
				long w = m_WriteL;
				for ( int i = 0; i < input.Length; i++ ) m_L[(int)((w + i) & Mask)] = input[i];
				m_WriteL = w + input.Length;
			}
			else if ( c == 1 )
			{
				long w = m_WriteR;
				for ( int i = 0; i < input.Length; i++ ) m_R[(int)((w + i) & Mask)] = input[i];
				m_WriteR = w + input.Length;
			}
		}

		/// <summary>True while samples keep arriving (main thread).</summary>
		public bool IsReceiving( float now )
		{
			long w = m_WriteL;
			if ( w != m_LastSeen ) { m_LastSeen = w; m_LastAdvance = now; }
			return w > 0 && now - m_LastAdvance < 0.25f;
		}

		/// <summary>
		/// Fills left/right (length n each, oldest first) with the last n samples resampled to <paramref name="targetRate"/>.
		/// The right channel falls back to the left one when the mixer is mono.
		/// </summary>
		public void Read( float[] left, float[] right, float targetRate = 48000f )
		{
			int n = left?.Length ?? right?.Length ?? 0;
			if ( n == 0 ) return;
			long wl = m_WriteL, wr = m_WriteR;
			bool stereo = wr > 0 && Math.Abs( wr - wl ) < Size / 2;
			double step = SampleRate / targetRate;
			double span = (n - 1) * step;
			if ( span > Size - 1024 ) step = (Size - 1024) / (double)Math.Max( 1, n - 1 );
			float g = ReadGain;
			for ( int i = 0; i < n; i++ )
			{
				double back = (n - 1 - i) * step;            // samples before the newest one
				double posL = wl - 1 - back;
				float l = Sample( m_L, posL ) * g;
				float r = stereo ? Sample( m_R, wr - 1 - back ) * g : l;
				if ( left != null ) left[i] = l;
				if ( right != null ) right[i] = r;
			}
		}

		static float Sample( float[] buf, double pos )
		{
			if ( pos < 0 ) return 0f;
			long i0 = (long)pos;
			float a = (float)(pos - i0);
			float s0 = buf[(int)(i0 & Mask)], s1 = buf[(int)((i0 + 1) & Mask)];
			return s0 + (s1 - s0) * a;
		}

		/// <summary>Test hook: feeds samples as the mixer would (channel 0/1).</summary>
		public void Feed( int channel, float[] samples )
		{
			if ( samples == null ) return;
			ProcessSingleChannel( new Sandbox.Audio.AudioChannel( channel ), new Span<float>( samples ) );
		}
	}

	/// <summary>AudioLink feed (SPEC §9.4/§9.6 IAudioLinkInput) reading a video player's <see cref="VideoAudioTap"/>.</summary>
	public sealed class VideoAudioLinkInput : global::VRC2Sbox.Extensions.AudioLink.IAudioLinkInput
	{
		public readonly VrcVideoPlayerComponent Player;
		public VideoAudioLinkInput( VrcVideoPlayerComponent player ) { Player = player; }

		public bool Fill( float[] left, float[] right )
		{
			var tap = Player?.AudioTap;
			bool ok = tap != null && SboxApi.Alive( Player ) && Player.IsPlaying && tap.IsReceiving( Sandbox.RealTime.Now );
			if ( !ok )
			{
				if ( left != null ) Array.Clear( left, 0, left.Length );
				if ( right != null ) Array.Clear( right, 0, right.Length );
				return false;
			}
			tap.Read( left, right, 48000f );
			return true;
		}
	}

	/// <summary>
	/// Native VRCAVProVideoSpeaker: marks an AudioSource as an output of an AVPro player. The player plays its sound at the
	/// enabled speaker nearest to the listener, with that AudioSource's volume / mute / spatial blend / distances.
	/// </summary>
	[Title( "VRC AVPro Video Speaker (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "speaker" )]
	public sealed class VrcVideoSpeakerComponent : Sandbox.Component, IUnityWrappable
	{
		static readonly List<VrcVideoSpeakerComponent> s_all = new();
		public static IReadOnlyList<VrcVideoSpeakerComponent> All => s_all;

		[Property] public VrcVideoPlayerComponent Player { get; set; }
		[Property] public VrcAudioSource Source { get; set; }
		/// <summary>VRChat ChannelMode name (StereoMix, MonoLeft, MonoRight, Three..Eight). Informational: the stream plays as authored.</summary>
		[Property] public string Mode { get; set; } = "StereoMix";
		/// <summary>VRChat ChannelMode numeric value as exported (scripts read it).</summary>
		public int ModeValue { get; set; } = -1;

		public UnityEngine.Component CreateUnityWrapper() => new VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker( this );

		protected override void OnEnabled() { if ( !s_all.Contains( this ) ) s_all.Add( this ); }
		protected override void OnDisabled() => s_all.Remove( this );
		protected override void OnDestroy() => s_all.Remove( this );

		/// <summary>The AudioSource of this speaker (property, else the one on the same object).</summary>
		public VrcAudioSource ResolveSource()
		{
			if ( SboxApi.Alive( Source ) ) return Source;
			var go = GameObject;
			return SboxApi.Alive( go ) ? SboxApi.GetComponent<VrcAudioSource>( go ) : null;
		}
	}
}
