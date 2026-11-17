using System;
using System.IO;
using System.Runtime.InteropServices;
using FishNet.Object;
using FishNet.Transporting;
using Steamworks;
using UnityEngine;
#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FishPunch.Samples.VoiceChat
{
    /// <summary>
    /// One player's voice. The peer that owns it records through Steam while the push to talk key is held, and sends each compressed
    /// chunk to the server, which relays it to every other observer. They decompress it and play it on this object's
    /// <see cref="AudioSource"/>. The capsule lights up, and its name tag says it is talking, while its player talks.
    /// </summary>
    /// <remarks>
    /// Both calls go unreliable: a lost chunk is a short gap, while a resent one would arrive too late to play. Facepunch keeps Steam's
    /// call that tells the friends list a player is speaking in game internal, so the friends list is not told.
    /// </remarks>
    public class VoiceChatPlayer : NetworkBehaviour
    {
#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
        [Tooltip("The key the owner holds to talk.")]
        [SerializeField]
        private Key _pushToTalkKey = Key.V;
#else
        [Tooltip("The key the owner holds to talk.")]
        [SerializeField]
        private KeyCode _pushToTalkKey = KeyCode.V;
#endif

        [Tooltip("The source received voice plays on. Set its spatial blend for positional voice.")]
        [SerializeField]
        private AudioSource _audioSource;

        [Tooltip("The renderer lit while this player talks.")]
        [SerializeField]
        private Renderer _bodyRenderer;

        [Tooltip("The name tag that says this player is talking.")]
        [SerializeField]
        private PlayerNameTag _playerNameTag;

        // Growable, since Facepunch reads up to 128 KiB from Steam at once, and read through GetBuffer, so a chunk allocates nothing once
        // the stream has grown to the largest chunk Steam returns.
        private readonly MemoryStream _recordedVoiceStream = new(RecordedVoiceStreamCapacity);
        // Guards the ring, which the main thread writes and the audio thread reads.
        private readonly object _playbackLock = new();
        private Material _bodyMaterial;
        private Color _bodyColor = Color.white;
        private byte[] _decompressedVoiceBuffer;
        private float[] _playbackSamples;
        private AudioClip _voiceClip;
        private int _playbackWriteIndex;
        private int _playbackReadIndex;
        private int _bufferedSampleCount;
        private bool _isPrebuffering = true;
        private uint _playbackSampleRate;
        private bool _isRecording;
        private float _lastVoiceTime = float.NegativeInfinity;
        private bool _isLit;

        // Steam recommends reading up to 8 KiB at once.
        private const int RecordedVoiceStreamCapacity = 8 * 1024;
        // How long the capsule stays lit after the last voice, in seconds.
        private const float TalkingHoldSeconds = 0.25f;
        // How much voice playback gathers before it starts, and again after running dry, in seconds.
        private const float PrebufferSeconds = 0.1f;

        /// <summary>
        /// Takes this capsule's own material instance, so lighting it leaves the shared asset alone.
        /// </summary>
        public override void OnStartClient()
        {
            base.OnStartClient();

            if (_bodyRenderer != null && _bodyMaterial == null)
            {
                _bodyMaterial = _bodyRenderer.material;
                _bodyColor = _bodyMaterial.color;
            }
        }

        /// <summary>
        /// Stops recording and drops any voice still waiting, so a pooled capsule starts its next life silent.
        /// </summary>
        public override void OnStopClient()
        {
            base.OnStopClient();
            SetRecording(false);

            lock (_playbackLock)
            {
                _bufferedSampleCount = 0;
                _playbackReadIndex = _playbackWriteIndex;
                _isPrebuffering = true;
            }
        }

        private void OnDestroy()
        {
            SetRecording(false);

            if (_voiceClip != null)
                Destroy(_voiceClip);

            if (_bodyMaterial != null)
                Destroy(_bodyMaterial);
        }

        /// <remarks>
        /// A held key is a property of the frame, and Steam has no callback for recorded voice, so both are read here. Steam keeps
        /// returning voice for a moment after recording stops, which is sent too. Nothing is read once Steam has shut down.
        /// </remarks>
        private void Update()
        {
            if (IsOwner && SteamClient.IsValid)
            {
                SetRecording(IsPushToTalkHeld());
                SendRecordedVoice();
            }

            bool isTalking = Time.unscaledTime - _lastVoiceTime < TalkingHoldSeconds;

            if (isTalking == _isLit)
                return;

            _isLit = isTalking;

            if (_bodyMaterial != null)
                _bodyMaterial.color = isTalking ? Color.green : _bodyColor;

            if (_playerNameTag != null)
                _playerNameTag.IsSpeaking = isTalking;
        }

        private bool IsPushToTalkHeld()
        {
#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;

            return keyboard is not null && keyboard[_pushToTalkKey].isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(_pushToTalkKey);
#else
            return false;
#endif
        }

        /// <remarks>Steam is not told to stop once it has shut down, as it has by the time a capsule is destroyed at quit.</remarks>
        private void SetRecording(bool isRecording)
        {
            if (isRecording == _isRecording)
                return;

            _isRecording = isRecording;

            if (SteamClient.IsValid)
                SteamUser.VoiceRecord = isRecording;
        }

        private void SendRecordedVoice()
        {
            _recordedVoiceStream.SetLength(0);

            // Facepunch checks for available voice first, and returns 0 when there is none or Steam refused the read.
            if (SteamUser.ReadVoiceData(_recordedVoiceStream) == 0)
                return;

            // FishNet writes the call as it is made, so the stream is free again once it returns.
            ServerRelayVoice(new ArraySegment<byte>(_recordedVoiceStream.GetBuffer(), 0, (int)_recordedVoiceStream.Length));
            _lastVoiceTime = Time.unscaledTime;
        }

        /// <summary>
        /// Relays the owner's voice to every other observer. A dedicated server only relays; a host also plays it for its own player.
        /// </summary>
        [ServerRpc]
        private void ServerRelayVoice(ArraySegment<byte> compressedVoice, Channel channel = Channel.Unreliable) => ObserversPlayVoice(compressedVoice);

        /// <summary>
        /// Plays a chunk of this player's voice. The owner is left out, so nobody hears themselves.
        /// </summary>
        /// <param name="compressedVoice">The compressed voice, read from FishNet's buffer and valid only during this call.</param>
        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversPlayVoice(ArraySegment<byte> compressedVoice, Channel channel = Channel.Unreliable)
        {
            if (compressedVoice.Array is not null && compressedVoice.Count > 0 && SteamClient.IsValid)
                PlayVoice(compressedVoice);
        }

        /// <remarks>
        /// Decompressed through Facepunch's pointer overload with both arrays pinned, since its array and stream overloads allocate a
        /// stream or a buffer on every call. The segment is read where it starts in its array, with no copy.
        /// </remarks>
        private void PlayVoice(ArraySegment<byte> compressedVoice)
        {
            if (_voiceClip == null)
                StartPlayback();

            GCHandle compressedVoiceHandle = GCHandle.Alloc(compressedVoice.Array, GCHandleType.Pinned);
            GCHandle decompressedVoiceHandle = GCHandle.Alloc(_decompressedVoiceBuffer, GCHandleType.Pinned);
            int decompressedByteCount;

            try
            {
                IntPtr compressedVoicePointer = Marshal.UnsafeAddrOfPinnedArrayElement(compressedVoice.Array, compressedVoice.Offset);
                decompressedByteCount = SteamUser.DecompressVoice(compressedVoicePointer, compressedVoice.Count, decompressedVoiceHandle.AddrOfPinnedObject(), _decompressedVoiceBuffer.Length);
            }
            finally
            {
                compressedVoiceHandle.Free();
                decompressedVoiceHandle.Free();
            }

            // Facepunch returns 0 for any refusal and keeps Steam's reason to itself.
            if (decompressedByteCount == 0)
            {
                Debug.LogWarning($"[{nameof(VoiceChatPlayer)}] could not decompress a voice chunk of [{compressedVoice.Count}] bytes.");

                return;
            }

            QueueSamples(decompressedByteCount);
            _lastVoiceTime = Time.unscaledTime;
        }

        /// <summary>
        /// Creates a one second ring and a streamed clip at Steam's optimal rate, and starts the source, on the first voice received.
        /// </summary>
        /// <remarks>
        /// Facepunch decompresses at <see cref="SteamUser.SampleRate"/>, one setting for the whole process, so every player sets it to the
        /// same optimal rate.
        /// </remarks>
        private void StartPlayback()
        {
            _playbackSampleRate = SteamUser.OptimalSampleRate;
            SteamUser.SampleRate = _playbackSampleRate;

            int sampleRate = (int)_playbackSampleRate;
            _decompressedVoiceBuffer = new byte[sampleRate * sizeof(short)];
            _playbackSamples = new float[sampleRate];

            _voiceClip = AudioClip.Create($"{name} Voice", sampleRate, 1, sampleRate, true, OnAudioRead);
            _audioSource.clip = _voiceClip;
            _audioSource.loop = true;
            _audioSource.Play();
        }

        /// <summary>
        /// Converts decompressed 16 bit little endian PCM to samples and adds them to the ring, dropping what does not fit.
        /// </summary>
        private void QueueSamples(int decompressedByteCount)
        {
            int ringLength = _playbackSamples.Length;
            int prebufferSampleCount = (int)(_playbackSampleRate * PrebufferSeconds);

            lock (_playbackLock)
            {
                for (int i = 0; i + 1 < decompressedByteCount && _bufferedSampleCount < ringLength; i += sizeof(short))
                {
                    short sample = (short)(_decompressedVoiceBuffer[i] | (_decompressedVoiceBuffer[i + 1] << 8));
                    _playbackSamples[_playbackWriteIndex] = sample / 32768f;
                    _playbackWriteIndex = (_playbackWriteIndex + 1) % ringLength;
                    _bufferedSampleCount++;
                }

                if (_bufferedSampleCount >= prebufferSampleCount)
                    _isPrebuffering = false;
            }
        }

        /// <summary>
        /// Fills the clip's next block from the ring on Unity's audio thread, with silence while prebuffering or once the ring runs dry.
        /// </summary>
        private void OnAudioRead(float[] data)
        {
            lock (_playbackLock)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    if (_bufferedSampleCount == 0)
                        _isPrebuffering = true;

                    if (_isPrebuffering)
                    {
                        data[i] = 0f;

                        continue;
                    }

                    data[i] = _playbackSamples[_playbackReadIndex];
                    _playbackReadIndex = (_playbackReadIndex + 1) % _playbackSamples.Length;
                    _bufferedSampleCount--;
                }
            }
        }
    }
}
