//
// MidiJack - MIDI Input Plugin for Unity
//
// Copyright (C) 2013-2016 Keijiro Takahashi
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//
using UnityEngine;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MidiJack
{
    public class MidiDriver
    {
        #region Internal Data

        class ChannelState
        {
            // Note state array
            // X<0    : Released on this frame
            // X=0    : Off
            // 0<X<=1 : On (X represents velocity)
            // 1<X<=2 : Triggered on this frame
            //          (X-1 represents velocity)
            public float[] _noteArray;

            // Knob number to knob value mapping
            public Dictionary<int, float> _knobMap;

            public ChannelState()
            {
                _noteArray = new float[128];
                _knobMap = new Dictionary<int, float>();
            }
        }

        // Channel state array
        ChannelState[] _channelArray;

        // Last update frame number
        int _lastFrame;

        #endregion

        #region Accessor Methods

        public float GetKey(MidiChannel channel, int noteNumber)
        {
            UpdateIfNeeded();
            var v = _channelArray[(int)channel]._noteArray[noteNumber];
            if (v > 1) return v - 1;
            if (v > 0) return v;
            return 0.0f;
        }

        public bool GetKeyDown(MidiChannel channel, int noteNumber)
        {
            UpdateIfNeeded();
            return _channelArray[(int)channel]._noteArray[noteNumber] > 1;
        }

        public bool GetKeyUp(MidiChannel channel, int noteNumber)
        {
            UpdateIfNeeded();
            return _channelArray[(int)channel]._noteArray[noteNumber] < 0;
        }

        public int[] GetKnobNumbers(MidiChannel channel)
        {
            UpdateIfNeeded();
            var cs = _channelArray[(int)channel];
            var numbers = new int[cs._knobMap.Count];
            cs._knobMap.Keys.CopyTo(numbers, 0);
            return numbers;
        }

        public float GetKnob(MidiChannel channel, int knobNumber, float defaultValue)
        {
            UpdateIfNeeded();
            var cs = _channelArray[(int)channel];
            if (cs._knobMap.ContainsKey(knobNumber)) return cs._knobMap[knobNumber];
            return defaultValue;
        }

        #endregion

        #region Event Delegates

        public delegate void NoteOnDelegate(MidiChannel channel, int note, float velocity);
        public delegate void NoteOffDelegate(MidiChannel channel, int note);
        public delegate void KnobDelegate(MidiChannel channel, int knobNumber, float knobValue);

        public NoteOnDelegate noteOnDelegate { get; set; }
        public NoteOffDelegate noteOffDelegate { get; set; }
        public KnobDelegate knobDelegate { get; set; }
        public ulong lastEventTimestampQpc { get; private set; }

        #endregion

        #region Editor Support

        #if UNITY_EDITOR

        // Update timer
        const float _updateInterval = 1.0f / 30;
        float _lastUpdateTime;

        bool CheckUpdateInterval()
        {
            var current = Time.realtimeSinceStartup;
            if (current - _lastUpdateTime > _updateInterval || current < _lastUpdateTime) {
                _lastUpdateTime = current;
                return true;
            }
            return false;
        }

        // Total message count
        int _totalMessageCount;

        public int TotalMessageCount {
            get {
                UpdateIfNeeded();
                return _totalMessageCount;
            }
        }

        // Message history
        Queue<MidiMessage> _messageHistory;

        public Queue<MidiMessage> History {
            get { return _messageHistory; }
        }

        #endif

        #endregion

        #region Public Methods

        MidiDriver()
        {
            _channelArray = new ChannelState[17];
            for (var i = 0; i < 17; i++)
                _channelArray[i] = new ChannelState();

            #if UNITY_EDITOR
            _messageHistory = new Queue<MidiMessage>();
            #endif
        }

        #endregion

        #region Private Methods

        void UpdateIfNeeded()
        {
            if (Application.isPlaying)
            {
                var frame = Time.frameCount;
                if (frame != _lastFrame) {
                    Update();
                    _lastFrame = frame;
                }
            }
            else
            {
                #if UNITY_EDITOR
                if (CheckUpdateInterval()) Update();
                #endif
            }
        }

        void Update()
        {
            // Update the note state array.
            foreach (var cs in _channelArray)
            {
                for (var i = 0; i < 128; i++)
                {
                    var x = cs._noteArray[i];
                    if (x > 1)
                        cs._noteArray[i] = x - 1; // Key down -> Hold.
                    else if (x < 0)
                        cs._noteArray[i] = 0; // Key up -> Off.
                }
            }

            // Process the message queue.
            while (true)
            {
                // If native plugin is not available, skip processing.
                if (!_nativeAvailable)
                {
                    return;
                }

                // Pop from the queue.
                ulong data = 0UL;
                try
                {
                    data = DequeueIncomingData();
                }
                catch (System.DllNotFoundException ex)
                {
                    BuildLogger.LogError("MidiJack plugin missing at runtime: " + ex.Message);
                    _nativeAvailable = false;
                    return;
                }
                catch (System.EntryPointNotFoundException ex)
                {
                    BuildLogger.LogError("MidiJack entry point not found at runtime: " + ex.Message);
                    _nativeAvailable = false;
                    return;
                }
                catch (System.Exception ex)
                {
                    BuildLogger.LogError("MidiJack DequeueIncomingData failed: " + ex);
                    _nativeAvailable = false;
                    return;
                }

                if (data == 0) break;

                lastEventTimestampQpc = GetLastDequeuedTimestampQpcSafe();

                // Parse the message.
                var message = new MidiMessage(data);

                // Split the first byte.
                var statusCode = message.status >> 4;
                var channelNumber = message.status & 0xf;

                // Note on message?
                if (statusCode == 9)
                {
                    var velocity = 1.0f / 127 * message.data2 + 1;
                    _channelArray[channelNumber]._noteArray[message.data1] = velocity;
                    _channelArray[(int)MidiChannel.All]._noteArray[message.data1] = velocity;
                    if (noteOnDelegate != null)
                        noteOnDelegate((MidiChannel)channelNumber, message.data1, velocity - 1);
                }

                // Note off message?
                if (statusCode == 8 || (statusCode == 9 && message.data2 == 0))
                {
                    _channelArray[channelNumber]._noteArray[message.data1] = -1;
                    _channelArray[(int)MidiChannel.All]._noteArray[message.data1] = -1;
                    if (noteOffDelegate != null)
                        noteOffDelegate((MidiChannel)channelNumber, message.data1);
                }

                // CC message?
                if (statusCode == 0xb)
                {
                    // Normalize the value.
                    var level = 1.0f / 127 * message.data2;
                    // Update the channel if it already exists, or add a new channel.
                    _channelArray[channelNumber]._knobMap[message.data1] = level;
                    // Do again for All-ch.
                    _channelArray[(int)MidiChannel.All]._knobMap[message.data1] = level;
                    if (knobDelegate != null)
                        knobDelegate((MidiChannel)channelNumber, message.data1, level);
                }

                #if UNITY_EDITOR
                // Record the message.
                _totalMessageCount++;
                _messageHistory.Enqueue(message);
                #endif
            }

            #if UNITY_EDITOR
            // Truncate the history.
            while (_messageHistory.Count > 8)
                _messageHistory.Dequeue();
            #endif
        }

        #endregion

        #region Native Plugin Interface

        #if UNITY_EDITOR || UNITY_STANDALONE
        [DllImport("MidiJackPlugin", EntryPoint = "MidiJackDequeueIncomingData")]
        public static extern ulong DequeueIncomingData();

        [DllImport("MidiJackPlugin", EntryPoint = "MidiJackCountEndpoints")]
        static extern int CountEndpoints();

        [DllImport("MidiJackPlugin", EntryPoint = "MidiJackGetLastDequeuedTimestampQpc")]
        static extern ulong GetLastDequeuedTimestampQpc();

        // Flag set after runtime check whether the native plugin is available.
        static bool _nativeAvailable = true;
        static bool _nativeTimestampAvailable = true;

        static ulong GetLastDequeuedTimestampQpcSafe()
        {
            if (!_nativeTimestampAvailable) return 0UL;
            try { return GetLastDequeuedTimestampQpc(); }
            catch (System.EntryPointNotFoundException)
            {
                // Older/macOS plugins still work, but use the managed midpoint fallback.
                _nativeTimestampAvailable = false;
                return 0UL;
            }
            catch
            {
                _nativeTimestampAvailable = false;
                return 0UL;
            }
        }

        [DllImport("MidiJackPlugin", EntryPoint = "MidiJackGetEndpointIDAtIndex")]
        static extern uint GetEndpointIdAtIndex(int index);

        [DllImport("MidiJackPlugin", EntryPoint = "MidiJackGetEndpointName")]
        static extern System.IntPtr GetEndpointNamePtr(uint id);

        /// <summary>
        /// How many MIDI input devices the native plugin currently holds open.
        /// </summary>
        /// <remarks>
        /// 這是整條 MIDI 路徑上唯一無法從 C# 看見的一段：`midiInOpen` 失敗（裝置
        /// 沒插、或被另一個程式獨佔）時外掛只是靜靜地不開，沒有回傳值、沒有記錄。
        /// 插件自己數的是**開成功的 handle**，所以 0 就是「一個都沒開起來」。
        /// </remarks>
        public static int OpenDeviceCount
        {
            get
            {
                if (!_nativeAvailable) return -1;
                try { return CountEndpoints(); }
                catch { return -1; }
            }
        }

        /// <summary>The name of the n-th open input device, or empty.</summary>
        public static string OpenDeviceName(int index)
        {
            if (!_nativeAvailable) return string.Empty;
            try
            {
                System.IntPtr ptr = GetEndpointNamePtr(GetEndpointIdAtIndex(index));
                return ptr == System.IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        static MidiDriver()
        {
            // Try to call the native function once to detect missing plugin early in player builds.
            try
            {
                // Availability checks must not dequeue: doing so could silently
                // discard the first note played while the driver initializes.
                CountEndpoints();
                _nativeAvailable = true;
            }
            catch (System.DllNotFoundException e)
            {
                BuildLogger.LogError("MidiJack native plugin not found in build: " + e.Message + "\nEnsure MidiJackPlugin.dll is included in the player Plugins folder and import settings target your platform.");
                _nativeAvailable = false;
            }
            catch (System.EntryPointNotFoundException e)
            {
                BuildLogger.LogError("MidiJack native entry point missing: " + e.Message + "\nPlugin binary may be incompatible with the player.");
                _nativeAvailable = false;
            }
            catch (System.Exception e)
            {
                BuildLogger.LogError("MidiJack native plugin check failed: " + e);
                _nativeAvailable = false;
            }
        }

        #else
        // Fallback definition for non-supported platforms (no-op)
        public static ulong DequeueIncomingData() { return 0UL; }
        static ulong GetLastDequeuedTimestampQpcSafe() { return 0UL; }
        public static int OpenDeviceCount { get { return -1; } }
        public static string OpenDeviceName(int index) { return string.Empty; }
        static bool _nativeAvailable = false;
        #endif

        #endregion

        #region Singleton Class Instance

        static MidiDriver _instance;

        public static MidiDriver Instance {
            get {
                if (_instance == null) {
                    _instance = new MidiDriver();
                    if (Application.isPlaying)
                        MidiStateUpdater.CreateGameObject(
                            new MidiStateUpdater.Callback(_instance.Update));
                }
                return _instance;
            }
        }

        #endregion
    }
}
