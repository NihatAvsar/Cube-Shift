using System;
using CubeShift.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubeShift.Audio.Editor
{
    /// <summary>Real imported-resource and Play Mode checks; no scene is created or saved.</summary>
    public static class ContactAtlasCheck
    {
        private const string Tag = "Contact Atlas · ";
        private const string Running = "CubeShift.QA.Atlas.Running";
        private const string TimeoutAt = "CubeShift.QA.Atlas.Deadline";
        private static double warmUntil;
        private static readonly string[] Cues =
        {
            "Room","Escapement","Beacon","RollA","RollB","RollC","Click","Back","Select",
            "Fall","Win","Ice","Jump","Fracture","Switch","Reject","Undo","Turntable"
        };
        private static void Require(bool ok, string error) { if (!ok) throw new InvalidOperationException(error); }

        [MenuItem("Tools/Cube Shift/QA/Validate imported sound resources")]
        public static void ValidateImported()
        {
            TextAsset bank = Resources.Load<TextAsset>("CubeShiftSound/contact-atlas");
            Require(bank != null,"The contact-atlas binary resource is missing.");
            byte[] bytes = bank.bytes;
            Require(bytes.Length > 700000 && bytes.Length <= 800000 && bytes[0]=='C' && bytes[1]=='S' &&
                bytes[2]=='B' && bytes[3]=='1' && bytes[8]==Cues.Length, "Unexpected sound resource header/size.");
            Shader shard = Resources.Load<Shader>("CubeShiftEffects/SignalShard");
            Require(shard != null && !ShaderUtil.ShaderHasError(shard),"The chamfered-shard shader is missing or has an import/compiler error.");
            Debug.Log("Contact Atlas: imported score, cue bank and shard shader found.");
        }

        public static void AssertLive()
        {
            Require(Application.isPlaying,"Enter Play Mode and allow the score to warm first.");
            // This is a deliberately destructive-in-memory *stress test*, not an ordinary player
            // interaction. Restrict it to the same automatically isolated sessions as CampaignPreferences.
            Require(Application.isBatchMode || !string.IsNullOrEmpty(SessionState.GetString("CubeShift.Editor.PreviewScene","")),
                "Run the live stress check in batch or an isolated preview session, never on a player's real settings.");
            var audio = CubeShiftAudio.Instance;
            var fx = JuiceEffectsManager.Instance;
            Require(audio != null && audio.ScoreReady && fx != null,"The persistent systems must finish warming first.");
            ValidateImported();
            var bank = new AudioClip[Cues.Length];
            int found = Inventory(bank);
            Require(found==Cues.Length,"Expected exactly 18 runtime clips. Found "+found+".");
            double maxPeak=0, maxSeam=0;
            for(int i=0;i<bank.Length;i++)
            {
                AudioClip clip=bank[i];
                Require(clip!=null && clip.channels==1 && clip.frequency==24000 && clip.samples>0,"Missing/invalid "+Cues[i]);
                Require(i>=3 || clip.samples==460800,"Score stems did not share an exact sample clock.");
                var pcm=new float[clip.samples];
                Require(clip.GetData(pcm,0),"Native SFX/score read failed for "+Cues[i]);
                double energy=0, peak=0;
                for(int j=0;j<pcm.Length;j++){energy+=(double)pcm[j]*pcm[j];peak=Math.Max(peak,Math.Abs(pcm[j]));}
                Require(energy/pcm.Length > .0001 && peak<.96,"Native clip is silent or clipped: "+Cues[i]);
                maxPeak=Math.Max(maxPeak,peak);
                if(i<3) maxSeam=Math.Max(maxSeam,Math.Abs(pcm[0]-pcm[pcm.Length-1]));
            }
            Require(maxSeam<.02, "Native loop boundary too large.");
            var sources = audio.GetComponents<AudioSource>();
            var effects = fx.GetComponentsInChildren<ParticleSystem>(true);
            int beforeChildren = fx.transform.childCount;
            bool canDraw = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if(canDraw && !PresentationSettings.ReducedEffects)
                Require(effects.Length==4,"The four URP effect lanes were not created when enabled.");
            if(PresentationSettings.ReducedEffects)
                foreach(var ps in effects) Require(ps.particleCount==0 && !ps.isPlaying,"Reduced mode has an unparked emitter.");
            int capacity=0;
            for(int i=0;i<effects.Length;i++) capacity+=effects[i].main.maxParticles;
            if(effects.Length!=0) Require(capacity==110,"Unexpected particle budget.");
            Require(sources.Length>=6 && sources.Length<=9,"Unexpected persistent source budget.");
            int[] cursors=new int[3]; int playingStems=0;
            for(int i=0;i<sources.Length;i++)
                if(sources[i].loop && sources[i].isPlaying)
                    for(int j=0;j<3;j++)
                        if(sources[i].clip==bank[j]){cursors[j]=sources[i].timeSamples;playingStems++;break;}
            if(playingStems==3)
            {
                AudioSettings.GetDSPBufferSize(out int buffer, out _);
                int tolerance=Math.Max(96,2*buffer*24000/Math.Max(1,AudioSettings.outputSampleRate));
                for(int i=1;i<3;i++)
                {
                    int distance=Math.Abs(cursors[0]-cursors[i]);
                    Require(Math.Min(distance,460800-distance)<=tolerance,"Score stems drifted out of phase.");
                }
            }

            float oldMusic=audio.MusicVolume, oldSfx=audio.SfxVolume;
            bool oldMute=audio.Muted, oldReduced=PresentationSettings.ReducedEffects;
            MusicState oldState=audio.CurrentMusicState;
            try
            {
                audio.PlayMusicState(MusicState.LevelSelect);
                audio.SetMuted(true);
                for(int i=0;i<sources.Length;i++) Require(sources[i].mute,"A lane escaped mute during a transition.");
                audio.SetMuted(false);
                audio.SetMusicVolume(.5f); audio.SetSfxVolume(.5f);
                foreach(float corrupt in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
                {
                    audio.SetMusicVolume(corrupt); audio.SetSfxVolume(corrupt);
                    Require(audio.MusicVolume==.5f && audio.SfxVolume==.5f,"Non-finite setting escaped the driver.");
                }
                audio.SetMusicVolume(-3f); audio.SetSfxVolume(8f);
                Require(audio.MusicVolume==0f && audio.SfxVolume==1f,"Finite out-of-range setting escaped the driver.");
                foreach(var source in sources)
                    Require(!float.IsNaN(source.volume) && !float.IsInfinity(source.volume) && source.volume>=0f && source.volume<=1f,
                        "Invalid gain reached a native Unity audio source.");
                audio.SetMusicVolume(.5f);
                audio.SetSfxVolume(.25f);
                audio.PlaySfx(bank[3]);
                AudioSource played=null;
                for(int i=0;i<sources.Length;i++) if(!sources[i].loop && sources[i].clip==bank[3]) played=sources[i];
                Require(played!=null,"Existing PlaySfx API did not route a contact cue.");
                if(played.isPlaying && played.outputAudioMixerGroup==null)
                {
                    float quarter=played.volume;
                    audio.SetSfxVolume(.5f);
                    Require(quarter>0 && Mathf.Abs(played.volume-2*quarter)<.0015f,"The SFX slider applied its gain more than once.");
                }

                PresentationSettings.ReducedEffects=false;
                // A reduced-effects cold start intentionally creates no pool; first re-enable
                // constructs its permanent lanes. Assert identity/capacity *after* that activation.
                effects=fx.GetComponentsInChildren<ParticleSystem>(true);
                beforeChildren=fx.transform.childCount; capacity=0;
                if(canDraw) Require(effects.Length==4,"Effects did not initialize on re-enable.");
                foreach(var ps in effects) {capacity+=ps.main.maxParticles;Require(ps.isPlaying,"Emitter did not resume.");}
                if(effects.Length!=0) Require(capacity==110,"Re-enabled effects have incorrect capacity.");
                for(int i=0;i<512;i++)
                {
                    fx.SpawnLandingDust(new Vector3(i%3,.6f,i%2));
                    if(i%7==0) fx.SpawnTileBreakParticles(Vector3.zero);
                    if(i%11==0) fx.SpawnButtonPressParticles(Vector3.zero,Color.cyan);
                    if(i%31==0) fx.SpawnVictoryConfetti();
                    audio.PlaySfx(bank[3+i%3]); // Bypass cooldown: deliberately saturate the three voices.
                }
                Require(fx.transform.childCount==beforeChildren && audio.GetComponents<AudioSource>().Length==sources.Length,
                    "Burst stress grew the source/emitter pool.");
                Require(Inventory(null)==found,"A contact allocated a new native AudioClip.");
                int visible=0;
                foreach(var ps in effects){Require(ps.particleCount<=ps.main.maxParticles,"Particle capacity exceeded.");visible+=ps.particleCount;}
                if(canDraw) Require(visible>0,"The burst pool emitted no visible particles.");
                PresentationSettings.ReducedEffects=true;
                fx.SpawnLandingDust(Vector3.one);
                fx.SpawnTileBreakParticles(Vector3.zero);
                fx.SpawnButtonPressParticles(Vector3.zero,Color.white);
                fx.SpawnVictoryConfetti();
                foreach(var ps in effects) Require(ps.particleCount==0 && !ps.isPlaying,"Reduced effects left a burst active.");
            }
            finally
            {
                foreach(var ps in effects) ps.Clear(false);
                foreach(var source in sources) if(!source.loop) source.Stop();
                audio.SetMusicVolume(oldMusic); audio.SetSfxVolume(oldSfx); audio.SetMuted(oldMute);
                audio.PlayMusicState(oldState,true); PresentationSettings.ReducedEffects=oldReduced;
            }
            Debug.Log($"Contact Atlas LIVE PASS: {found} cached native clips, pk {maxPeak:F4}, seam {maxSeam:F5}; " +
                $"{playingStems}/3 stems reporting playback; {sources.Length} fixed sources, {effects.Length} emitters, " +
                $"capacity {capacity}, 512 burst/action iterations. Renderer: {SystemInfo.graphicsDeviceType}. Settings restored.");
        }

        private static int Inventory(AudioClip[] result)
        {
            int n=0;
            foreach(AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if(clip==null || !clip.name.StartsWith(Tag,StringComparison.Ordinal)) continue;
                n++;
                if(result==null) continue;
                string label=clip.name.Substring(Tag.Length);
                int index=Array.IndexOf(Cues,label);
                Require(index>=0 && result[index]==null,"Unexpected or duplicate native cue: "+label);
                result[index]=clip;
            }
            return n;
        }

        // Batch entry: do not pass -quit. EnterPlaymode reloads assemblies, so carry only a session flag.
        [InitializeOnLoadMethod]
        private static void ResumeBatch()
        {
            if(!Application.isBatchMode || !SessionState.GetBool(Running,false)) return;
            EditorApplication.update-=Poll;
            EditorApplication.update+=Poll;
        }

        public static void RunBatch()
        {
            Require(Application.isBatchMode,"RunBatch is for a disposable batch editor session.");
            try
            {
                ValidateImported();
                warmUntil=0;
                SessionState.SetBool(Running,true);
                SessionState.SetFloat(TimeoutAt,(float)EditorApplication.timeSinceStartup+120f);
                ResumeBatch();
                EditorApplication.EnterPlaymode();
            }
            catch(Exception error){Finish(1,error);}
        }

        private static void Poll()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>SessionState.GetFloat(TimeoutAt,0f))
                    throw new TimeoutException("Timed out waiting for Play Mode and readable native score buffers.");
                if(!Application.isPlaying || !CubeShiftAudio.Instance.ScoreReady) return;
                if(warmUntil==0) warmUntil=EditorApplication.timeSinceStartup+.70;
                if(EditorApplication.timeSinceStartup<warmUntil) return; // Give scheduled sources time to advance.
                AssertLive(); Finish(0,null);
            }
            catch(Exception error){Finish(1,error);}
        }

        private static void Finish(int code, Exception error)
        {
            SessionState.SetBool(Running,false); EditorApplication.update-=Poll;
            if(error!=null) Debug.LogException(error);
            EditorApplication.Exit(code);
        }
    }
}
