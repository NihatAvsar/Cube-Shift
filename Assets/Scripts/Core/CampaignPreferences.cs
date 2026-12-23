using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CubeShift.Core
{
    // Unity stores PlayerPrefs by company/product, not by project path. An automated
    // editor run in a temporary clone must not change the owner's actual save.
    internal static class CampaignPreferences
    {
#if UNITY_EDITOR
        private static Dictionary<string, int> numbers;
        private static Dictionary<string, float> times;
        private static Dictionary<string, string> labels;
        internal static void BeginTemporarySession()
        {
            numbers = new Dictionary<string, int>();
            times = new Dictionary<string, float>();
            labels = new Dictionary<string, string>();
        }
        private static bool IsTemporary
        {
            get
            {
                if (numbers == null && (Application.isBatchMode ||
                    !string.IsNullOrEmpty(UnityEditor.SessionState.GetString("CubeShift.Editor.PreviewScene", ""))))
                    BeginTemporarySession();
                return numbers != null;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession() { numbers = null; times = null; labels = null; ResetStoreCache(); }
#endif
        internal static bool InTemporarySession
        {
            get {
#if UNITY_EDITOR
                return IsTemporary;
#else
                return false;
#endif
            }
        }
        // One bounded transaction per explicit Save(). A platform error leaves exactly
        // the caller's dirty game keys in RAM; ordinary reads/writes continue the run.
        // No global reset, recovery file, network or implicit retry after a failure.
        private enum Kind : byte { Deleted, Number, Time, Text }
        private readonly struct Entry
        {
            public readonly Kind Type; public readonly int Number; public readonly float Time; public readonly string Text;
            public Entry(Kind kind,int n=0,float t=0,string s=null) { Type=kind;Number=n;Time=t;Text=s; }
            public void Apply(string key)
            {
                switch(Type) {
                case Kind.Deleted:PlayerPrefs.DeleteKey(key);break;
                case Kind.Number:PlayerPrefs.SetInt(key,Number);break;
                case Kind.Time:PlayerPrefs.SetFloat(key,Time);break;
                case Kind.Text:PlayerPrefs.SetString(key,Text);break;
                }
            }
        }
        private const int MaxOwnedKeys=1280; // 100 historical slots x 10 + fixed preferences
        private static readonly Dictionary<string,Entry> dirty=new(),known=new();
        private static bool sessionOnly,readUnavailable,preservedOlderSave;
        // A player process starts with fresh static storage. The Editor may reuse its domain.
        private static void ResetStoreCache()
        {dirty.Clear();known.Clear();readUnavailable=sessionOnly=preservedOlderSave=false;}
        internal static bool PreservedOlderSave=>SessionOnly && preservedOlderSave;
        internal static bool SessionOnly=>sessionOnly && !InTemporarySession;
        private static bool StorageFault(Exception e) => e is PlayerPrefsException || e is IOException || e is UnauthorizedAccessException;
        private static void Put(Dictionary<string,Entry> map,string key,Entry entry)
        {
            // A new caller must observe the finite Atlas key space; never evict another record.
            if(!map.ContainsKey(key) && map.Count>=MaxOwnedKeys)
                throw new InvalidOperationException("The finite campaign preference key budget was exceeded.");
            map[key]=entry;
        }
        private static void Remember(string key,Entry entry) { Put(known,key,entry); }
        private static bool GetCached(string key,out Entry v) => dirty.TryGetValue(key,out v) || (readUnavailable && known.TryGetValue(key,out v));
        public static string GetString(string key,string fallback)
        {
#if UNITY_EDITOR
            if(IsTemporary)return labels.TryGetValue(key,out var s)?s:fallback;
#endif
            if(GetCached(key,out var v))return v.Type==Kind.Text?v.Text:fallback;
            if(readUnavailable)return fallback;
            try{var result=PlayerPrefs.GetString(key,fallback);if(result!=fallback)Remember(key,new Entry(Kind.Text,s:result));return result;}
            catch(Exception e) when(StorageFault(e)){readUnavailable=sessionOnly=true;return known.TryGetValue(key,out v)&&v.Type==Kind.Text?v.Text:fallback;}
        }
        public static int GetInt(string key,int fallback)
        {
#if UNITY_EDITOR
            if(IsTemporary)return numbers.TryGetValue(key,out var n)?n:fallback;
#endif
            if(GetCached(key,out var v))return v.Type==Kind.Number?v.Number:fallback;
            if(readUnavailable)return fallback;
            try{int result=PlayerPrefs.GetInt(key,fallback);if(result!=fallback)Remember(key,new Entry(Kind.Number,n:result));return result;}
            catch(Exception e) when(StorageFault(e)){readUnavailable=sessionOnly=true;return known.TryGetValue(key,out v)&&v.Type==Kind.Number?v.Number:fallback;}
        }
        public static float GetFloat(string key,float fallback)
        {
#if UNITY_EDITOR
            if(IsTemporary)return times.TryGetValue(key,out var n)?n:fallback;
#endif
            if(GetCached(key,out var v))return v.Type==Kind.Time?v.Time:fallback;
            if(readUnavailable)return fallback;
            try{float result=PlayerPrefs.GetFloat(key,fallback);if(result!=fallback)Remember(key,new Entry(Kind.Time,t:result));return result;}
            catch(Exception e) when(StorageFault(e)){readUnavailable=sessionOnly=true;return known.TryGetValue(key,out v)&&v.Type==Kind.Time?v.Time:fallback;}
        }
        public static void SetString(string key,string value)
        {
#if UNITY_EDITOR
            if(IsTemporary){labels[key]=value;return;}
#endif
            Put(dirty,key,new Entry(Kind.Text,s:value));
        }
        public static void SetInt(string key,int value)
        {
#if UNITY_EDITOR
            if(IsTemporary){numbers[key]=value;return;}
#endif
            Put(dirty,key,new Entry(Kind.Number,n:value));
        }
        public static void SetFloat(string key,float value)
        {
#if UNITY_EDITOR
            if(IsTemporary){times[key]=value;return;}
#endif
            Put(dirty,key,new Entry(Kind.Time,t:value));
        }
        public static void DeleteKey(string key)
        {
#if UNITY_EDITOR
            if(IsTemporary){numbers.Remove(key);times.Remove(key);labels.Remove(key);return;}
#endif
            Put(dirty,key,new Entry(Kind.Deleted));
        }
        private static bool MatchesDisk(string key,Entry val)
        {
            if (!PlayerPrefs.HasKey(key)) return val.Type==Kind.Deleted;
            // A mismatching type is not safe to overwrite either. Atlas numeric values
            // are finite and non-negative; the fallbacks do not represent valid saves.
            return val.Type switch {
                Kind.Number => PlayerPrefs.GetInt(key,int.MinValue)==val.Number && val.Number!=int.MinValue,
                Kind.Time => PlayerPrefs.GetFloat(key,float.NaN).Equals(val.Time) && !float.IsNaN(val.Time),
                Kind.Text => val.Text!=null && val.Text!="__AtlasMissingText__" &&
                             string.Equals(PlayerPrefs.GetString(key,"__AtlasMissingText__"),val.Text,StringComparison.Ordinal),
                _=>false
            };
        }
        private static bool Flush()
        {
            try
            {
                // Only a manual retry probes recovery of a previously unreadable store.
                if(readUnavailable)
                {
                    PlayerPrefs.GetInt("CubeShift.Progress.UnlockedLevel",1);
                    // If initial reads failed, a newly revealed durable save may be
                    // older progress this session never saw. Never overwrite it with
                    // fallback defaults, and never delete it during an implicit merge.
                    // Preflight every pending key BEFORE applying the first mutation.
                    foreach(var kv in dirty)
                        if(PlayerPrefs.HasKey(kv.Key) && !MatchesDisk(kv.Key,kv.Value) &&
                           (!known.TryGetValue(kv.Key,out var prior) || !MatchesDisk(kv.Key,prior)))
                        {preservedOlderSave=true;return false;}
                }
                foreach(var kv in dirty)kv.Value.Apply(kv.Key);
                PlayerPrefs.Save();
                foreach(var kv in dirty)Remember(kv.Key,kv.Value);
                dirty.Clear();readUnavailable=sessionOnly=preservedOlderSave=false;return true;
            }
            catch(Exception e) when(StorageFault(e)){sessionOnly=true;return false;}
        }
        public static void Save()
        {
            if(InTemporarySession || sessionOnly)return;
            Flush();
        }
        internal static bool TrySaveSession() => InTemporarySession || !sessionOnly || Flush();
    }
}
