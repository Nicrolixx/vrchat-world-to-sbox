using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace VRC2Sbox.Extensions.AudioLink
{
	/// <summary>
	/// Custom audio feed for AudioLink (e.g. a video-player extension). Fill both arrays with the last
	/// <see cref="AudioLinkCrt.SampleCount"/> output samples at 48 kHz, oldest first (like Unity's AudioSource.GetOutputData).
	/// Return false when nothing is playing (AudioLink then receives silence).
	/// </summary>
	public interface IAudioLinkInput
	{
		bool Fill( float[] left, float[] right );
	}

	/// <summary>
	/// Reconstructs what a <see cref="VrcAudioSource"/> is outputting, from the decoded PCM of its clip and its playback time.
	/// s&amp;box exposes no per-voice output buffer (SoundHandle only has Amplitude), so the clip is decoded once
	/// (SoundFile.GetSamplesInterleavedAsync) and cached per SoundFile.
	/// </summary>
	public static class AudioLinkClipReader
	{
		sealed class Pcm
		{
			public Task<short[]> Pending;
			public short[] Samples;
			public int Channels = 1;
			public int Rate = 44100;
			public int Frames;
			public bool Failed;
		}

		static readonly Dictionary<Sandbox.SoundFile, Pcm> s_cache = new();

		/// <summary>Frees all decoded clips.</summary>
		public static void ClearCache() => s_cache.Clear();

		static Pcm Get( Sandbox.SoundFile file )
		{
			if ( file == null ) return null;
			if ( !s_cache.TryGetValue( file, out var p ) )
			{
				p = new Pcm();
				s_cache[file] = p;
				try
				{
					// s&box API: verify — SoundFile.GetSamplesInterleavedAsync(): stereo stays interleaved L,R; other layouts are mono.
					p.Pending = file.GetSamplesInterleavedAsync();
					// s&box API: verify — SoundFile.Rate / SoundFile.Channels
					p.Rate = file.Rate > 0 ? file.Rate : 44100;
					p.Channels = file.Channels == 2 ? 2 : 1;
				}
				catch ( Exception e )
				{
					p.Failed = true;
					SboxApi.WarnOnce( "al-pcm-" + file.ResourcePath, "[AudioLink] cannot decode " + file.ResourcePath + ": " + e.Message );
				}
			}
			if ( p.Samples == null && !p.Failed && p.Pending != null && p.Pending.IsCompleted )
			{
				if ( p.Pending.Status == TaskStatus.RanToCompletion && p.Pending.Result != null )
				{
					p.Samples = p.Pending.Result;
					p.Frames = p.Samples.Length / p.Channels;
				}
				else
				{
					p.Failed = true;
					SboxApi.WarnOnce( "al-pcm-" + file.ResourcePath, "[AudioLink] no PCM data for " + file.ResourcePath + " (AudioLink stays silent for this clip)." );
				}
				p.Pending = null;
			}
			return p;
		}

		/// <summary>
		/// Fills left/right (oldest first) with what the source is playing. channel: 0 = left (or mono mix when
		/// <paramref name="monoMix"/>), 1 = right. Returns false if nothing could be read (arrays are zeroed).
		/// </summary>
		public static bool Fill( VrcAudioSource src, float[] left, float[] right, bool monoMix = false )
		{
			if ( !SboxApi.Alive( src ) || !src.IsPlaying || src.Mute || src.Volume <= 0f )
			{
				Clear( left ); Clear( right );
				return false;
			}
			var p = Get( src.ClipFile );
			if ( p == null || p.Samples == null || p.Frames <= 1 )
			{
				Clear( left ); Clear( right );
				return false;
			}

			var pcm = p.Samples;
			int ch = p.Channels;
			int frames = p.Frames;
			bool loop = src.Loop;
			double step = Math.Max( 0.01, src.Pitch ) * p.Rate / 48000.0;
			double newest = src.Time * (double)p.Rate;
			int n = AudioLinkCrt.SampleCount;
			const float k = 1f / 32768f;

			for ( int i = 0; i < n; i++ )
			{
				double t = newest - (n - 1 - i) * step;
				if ( t < 0 )
				{
					if ( !loop ) { if ( left != null ) left[i] = 0f; if ( right != null ) right[i] = 0f; continue; }
					t %= frames;
					if ( t < 0 ) t += frames;
				}
				else if ( t >= frames )
				{
					if ( !loop ) { if ( left != null ) left[i] = 0f; if ( right != null ) right[i] = 0f; continue; }
					t %= frames;
				}
				int i0 = (int)t;
				int i1 = i0 + 1 < frames ? i0 + 1 : (loop ? 0 : i0);
				float a = (float)(t - i0);
				float l, r;
				if ( ch == 2 )
				{
					l = (pcm[i0 * 2] + (pcm[i1 * 2] - pcm[i0 * 2]) * a) * k;
					r = (pcm[i0 * 2 + 1] + (pcm[i1 * 2 + 1] - pcm[i0 * 2 + 1]) * a) * k;
				}
				else
				{
					l = r = (pcm[i0] + (pcm[i1] - pcm[i0]) * a) * k;
				}
				if ( monoMix ) l = r = (l + r) * 0.5f;
				if ( left != null ) left[i] = l;
				if ( right != null ) right[i] = r;
			}
			return true;
		}

		static void Clear( float[] a ) { if ( a != null ) Array.Clear( a, 0, a.Length ); }
	}
}
