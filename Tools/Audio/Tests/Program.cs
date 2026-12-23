using System;
using System.IO;
using CubeShift.Audio;

internal static class Program
{
    // CRC-32 of each signed little-endian PCM stream, taken from the independent Python reference decoder.
    private static readonly uint[] Reference =
    {
        0x1edb6aedu,0x12e2644bu,0x64556395u,0xed5d8e97u,0x94b150ecu,0x36c0f47eu,0xd284de8fu,
        0x629371eeu,0x0ecd22acu,0xfd734820u,0x01d81c5au,0x2ee8f449u,0x0c693961u,0x60873552u,
        0x6dabf5d7u,0xb2f449c8u,0xec2fbcf9u,0x1e8e1194u
    };

    private static void Expect(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    private static uint CrcByte(uint c, byte b)
    {
        c ^= b;
        for (int i=0; i<8; i++) c = (c>>1) ^ ((c&1)!=0 ? 0xedb88320u : 0u);
        return c;
    }

    private static void RejectDamagedBanks(byte[] source)
    {
        Expect(!ClockworkBank.TryOpen(null,out _),"null");
        Expect(!ClockworkBank.TryOpen(new byte[0],out _),"empty");
        var copy = (byte[])source.Clone();
        foreach (int p in new[]{0,3,4,8,12,16,20,26,28,32,36,42,60,76,252,268})
        {
            copy[p] ^= 255;
            Expect(!ClockworkBank.TryOpen(copy,out _),"invalid table at "+p);
            copy[p] ^= 255;
        }
        Array.Resize(ref copy,source.Length-1);
        Expect(!ClockworkBank.TryOpen(copy,out _),"truncated payload");
        Array.Resize(ref copy,source.Length+1);
        Expect(!ClockworkBank.TryOpen(copy,out _),"trailing bytes");
    }

    private static void CheckPcm(ClockworkBank bank)
    {
        long total=0;
        float peak=0, edge=0;
        foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
        {
            if (id == SoundId.Count) continue;
            int n = bank.SampleCount(id);
            var pcm = new float[n];
            var reader = bank.Open(id);
            Expect(reader.Read(pcm)==n && reader.Read(pcm)==0, "full read "+id);
            uint crc=uint.MaxValue; double energy=0, mean=0; float max=0;
            foreach (float f in pcm)
            {
                int sample = (int)(f*32768);
                crc=CrcByte(CrcByte(crc,(byte)sample),(byte)(sample>>8));
                mean+=f; energy+=f*f; max=Math.Max(max,Math.Abs(f));
            }
            Expect(~crc==Reference[(int)id],"reference PCM mismatch "+id);
            double rms=Math.Sqrt(energy/n);
            Expect(max<.95f && rms>.012 && Math.Abs(mean/n)<.009, "signal metrics "+id);
            if ((int)id<3)
            {
                float seam=Math.Abs(pcm[0]-pcm[n-1]);
                Expect(n==ClockworkBank.StemSamples && seam<.02f,"loop "+id);
                edge=Math.Max(edge,seam);
            }
            else Expect(Math.Abs(pcm[0])<.001f && Math.Abs(pcm[n-1])<.002f, "cue boundaries "+id);
            peak=Math.Max(peak,max); total+=n;

            // Blocks deliberately cross odd/even nibble boundaries and write at nonzero destination offsets.
            foreach (int width in new[]{1,3,127,1025,ClockworkBank.ChunkSamples})
            {
                reader=bank.Open(id); int at=0;
                var block=new float[width+2];
                block[0]=2; block[width+1]=3;
                while (at<n)
                {
                    int got=reader.Read(block,1,width); Expect(got>0,"unexpected EOF");
                    for (int j=0;j<got;j++) if (block[j+1]!=pcm[at+j]) throw new Exception("chunk mismatch "+id);
                    at+=got;
                }
                Expect(block[0]==2 && block[width+1]==3 && reader.Read(block,1,width)==0,"bounds");
            }
        }
        Console.WriteLine($"PASS: {Reference.Length} C# tracks = {total:N0} exact Python PCM frames, 5 chunk widths; peak {peak:F4}, max loop-edge delta {edge:F5}.");
    }

    private static void CheckInputSanitation()
    {
        // Test exactly the same helper used for loading and changing Unity PlayerPrefs.
        float[] pathological={float.NaN,float.NegativeInfinity,float.PositiveInfinity,float.MinValue,
            -3f,-.01f,0f,.37f,1f,1.002f,23f,float.MaxValue};
        int checkedValues=0;
        foreach(float input in pathological)
        foreach(float authored in pathological)
        {
            float expectedDefault=AudioValues.Finite(authored)?Math.Clamp(authored,0f,1f):.72f;
            float expected=AudioValues.Finite(input)?Math.Clamp(input,0f,1f):expectedDefault;
            float actual=AudioValues.ReadVolume(input,authored,.72f);
            Expect(actual==expected,"persisted volume fallback");
            Expect(AudioValues.Level(input,.43f)==(AudioValues.Finite(input)?Math.Clamp(input,0f,1f):.43f),
                "live invalid input did not preserve last value");
            float weight=AudioValues.FadeWeight(input,authored);
            Expect(AudioValues.Finite(weight) && weight>=0f && weight<=1f,"bad fade coefficient");
            if(!AudioValues.Finite(input) || input<=0f) Expect(weight==0f,"invalid/negative delta advances fade");
            float[] stems={float.NaN,23f,float.NegativeInfinity}, decks={.88f,.13f,float.PositiveInfinity};
            ScoreMix mix=ScoreMix.For(MusicState.Gameplay,255,1,5,false,false);
            mix.Advance(stems,decks,int.MaxValue,input);
            float sum=0f;
            for(int k=0;k<3;k++)
            {
                Expect(AudioValues.Finite(stems[k]) && stems[k]>=0f && AudioValues.Finite(decks[k]) && decks[k]>=0f,
                    "bad persisted/envelope input escaped the repaired mix");
                sum+=stems[k]+decks[k];
            }
            Expect(sum<=1.000001f,"invalid envelope recovery consumed headroom");
            checkedValues++;
        }
        Expect(AudioValues.ReadVolume(float.NaN,float.PositiveInfinity,.86f)==.86f,"Sfx default fallback");
        Expect(AudioValues.FadeWeight(.2f,float.NaN)==AudioValues.FadeWeight(.2f,AudioValues.FadeDefault),
            "invalid Inspector duration fallback");
        Expect(!AudioValues.ReadToggle(int.MinValue) && !AudioValues.ReadToggle(2) &&
            !AudioValues.ReadToggle(0) && AudioValues.ReadToggle(1),"invalid toggle should use safe default");
        var invalidState=ScoreMix.For((MusicState)int.MinValue,0,0,0,false,false,int.MaxValue);
        var main=ScoreMix.For(MusicState.MainMenu,0,0,0,false,false);
        Expect(invalidState.Room==main.Room && invalidState.Clock==main.Clock && invalidState.Beacon==main.Beacon,
            "invalid mode fallback");
        Console.WriteLine($"PASS: {checkedValues} corrupted/saturated setting and fade pairs, repaired gain vectors, toggle and state defaults.");
    }

    private static double[,] Covariance(float[][] stems)
    {
        double[,] cov=new double[3,3];
        int n=stems[0].Length;
        for(int i=0;i<3;i++) for(int j=i;j<3;j++)
        {
            double sum=0;
            for(int k=0;k<n;k++) sum+=(double)stems[i][k]*stems[j][k];
            cov[i,j]=cov[j,i]=sum/n;
        }
        return cov;
    }

    private static double Power(double[,] cov,double[] weights)
    {
        double energy=0;
        for(int i=0;i<3;i++) for(int j=0;j<3;j++) energy+=cov[i,j]*weights[i]*weights[j];
        return energy;
    }

    private static void CheckMono(ClockworkBank bank)
    {
        const double cutoff=200d;
        double coeff=Math.Exp(-2d*Math.PI*cutoff/ClockworkBank.Rate);
        float[][] raw=new float[3][], phone=new float[3][];
        for(int i=0;i<3;i++)
        {
            int n=bank.SampleCount((SoundId)i);
            raw[i]=new float[n];phone[i]=new float[n];
            var read=bank.Open((SoundId)i);read.Read(raw[i]);
            double lastX=0,lastY=0;
            // Warm across an entire previous period, then save the steady periodic high-pass signal.
            for(int pass=0;pass<2;pass++) for(int j=0;j<n;j++)
            {
                double value=raw[i][j], next=coeff*(lastY+value-lastX);
                lastX=value;lastY=next;
                phone[i][j]=(float)next;
            }
        }
        double[,] full=Covariance(raw), thin=Covariance(phone);
        double maxCorrelation=0;
        for(int i=0;i<3;i++) for(int j=i+1;j<3;j++)
            maxCorrelation=Math.Max(maxCorrelation,Math.Abs(full[i,j]/Math.Sqrt(full[i,i]*full[j,j])));
        Expect(maxCorrelation<.2d,"source stems excessively correlated");
        double worstInterference=1d, worstFold=1d, worstPhone=1d, lowestPhoneRms=1d, maxChannelBias=0d;
        int cases=0;
        for(int chapter=0;chapter<5;chapter++) for(int section=0;section<4;section++) for(int phase=0;phase<13;phase++)
        {
            ScoreMix mix;
            if(phase<=8) mix=ScoreMix.For(MusicState.Gameplay,255,(1<<phase)-1,4,false,false,chapter,(ScoreSection)section);
            else if(phase==9) mix=ScoreMix.For(MusicState.LevelSelect,255,0,4,false,false,chapter,(ScoreSection)section);
            else if(phase==10) mix=ScoreMix.For(MusicState.MainMenu,255,0,4,false,false,chapter,(ScoreSection)section);
            else mix=ScoreMix.For(MusicState.Gameplay,255,0,4,phase==11,phase==12,chapter,(ScoreSection)section);
            double[] w={mix.Room,mix.Clock,mix.Beacon}, left=new double[3], right=new double[3], mid=new double[3], side=new double[3];
            double mono=Power(full,w), handset=Power(thin,w), incoherent=0d;
            for(int i=0;i<3;i++) incoherent+=full[i,i]*w[i]*w[i];
            double interference=10*Math.Log10(mono/incoherent);
            double phoneLoss=10*Math.Log10(handset/mono);
            double phoneRms=Math.Sqrt(handset)*ScoreMix.MusicGain*AudioValues.MusicDefault;
            worstInterference=Math.Min(worstInterference,interference);
            worstPhone=Math.Min(worstPhone,phoneLoss);
            lowestPhoneRms=Math.Min(lowestPhoneRms,phoneRms);
            Expect(interference>-1d && phoneLoss>-7d && phoneRms>.009d,"mono mix lost body");
            for(int model=0;model<2;model++)
            {
                // Two explicit pan laws: equal-power and linear amplitude. Neither assumes or
                // claims a particular FMOD/device transfer function. All tracks themselves are mono.
                for(int i=0;i<3;i++)
                {
                    double position=ScoreMix.Pan(i);
                    left[i]=w[i]*(model==0?Math.Cos((1+position)*Math.PI/4):1-Math.Max(0d,position));
                    right[i]=w[i]*(model==0?Math.Sin((1+position)*Math.PI/4):1+Math.Min(0d,position));
                    mid[i]=(left[i]+right[i])*.5d; side[i]=(left[i]-right[i])*.5d;
                }
                double m=Power(full,mid), d=Power(full,side);
                double fold=10*Math.Log10(m/(m+d));
                double bias=Math.Abs(10*Math.Log10(Power(full,left)/Power(full,right)));
                worstFold=Math.Min(worstFold,fold); maxChannelBias=Math.Max(maxChannelBias,bias);
                Expect(fold>-.5d && bias<3d,"stereo fold-down/imbalance");
                cases++;
            }
        }
        Console.WriteLine($"PASS: {cases} decoded-signal pan/profile combinations; worst cross-stem interference {worstInterference:F3} dB; |r| <= {maxCorrelation:F4}; fold-down {worstFold:F3} dB, max L/R bias {maxChannelBias:F2} dB. 200 Hz single-pole high-pass worst loss {worstPhone:F2} dB, minimum modeled phone RMS {20*Math.Log10(lowestPhoneRms):F2} dBFS (not a device capture).");
    }

    private static void CheckArrangementClock()
    {
        const int rate=ClockworkBank.Rate, barSamples=ScoreArc.SamplesPerBar;
        const double start=.10d;
        Expect(ClockworkBank.StemSamples==8*barSamples && ScoreArc.Bars==32,"bank/score bar alignment");
        ScoreArc clock=default;clock.SetSceneState(MusicState.Gameplay,0);clock.Schedule(start);
        clock.Observe(start-.01d);
        Expect(clock.Frame==0 && clock.Section==ScoreSection.Opening,"scheduled head silence");
        for(int bar=1;bar<=256;bar++)
        {
            long absolute=(long)bar*barSamples;
            clock.Observe(start+(absolute-1)/(double)rate);
            Expect(clock.Frame==absolute-1 && clock.Section==ScoreArc.AtBar(bar-1),"pre-boundary change");
            clock.Observe(start+absolute/(double)rate);
            Expect(clock.Frame==absolute && clock.LoopFrame==absolute%ClockworkBank.StemSamples &&
                clock.Section==ScoreArc.AtBar(bar),"missed scored boundary");
            clock.Observe(start+(absolute+1)/(double)rate);
            Expect(clock.Frame==absolute+1 && clock.Section==ScoreArc.AtBar(bar),"unstable boundary");
        }
        Expect(ScoreArc.AtBar(3)==ScoreSection.Opening && ScoreArc.AtBar(4)==ScoreSection.Body &&
            ScoreArc.AtBar(15)==ScoreSection.Body && ScoreArc.AtBar(16)==ScoreSection.Rest &&
            ScoreArc.AtBar(19)==ScoreSection.Rest && ScoreArc.AtBar(20)==ScoreSection.Return &&
            ScoreArc.AtBar(31)==ScoreSection.Return && ScoreArc.AtBar(32)==ScoreSection.Opening,"32-bar section sequence");

        // DSP time can restart after an audio device reconfiguration. The three clips'
        // starting sample and extended arrangement preserve their previous logical phase.
        var oldFrame=clock.Frame; int oldLoop=clock.LoopFrame; var oldSection=clock.Section;
        clock.Schedule(.2);
        clock.Observe(.19);
        Expect(clock.Frame==oldFrame && clock.LoopFrame==oldLoop && clock.Section==oldSection,"resume lost score phase");
        clock.Observe(.2+barSamples/(double)rate);
        Expect(clock.Frame==oldFrame+barSamples,"rescheduled bar drift");
        clock.Observe(double.NaN);clock.Observe(double.NegativeInfinity);
        Expect(clock.Frame==oldFrame+barSamples,"invalid device time changed score clock");

        ScoreArc retry=default;retry.SetSceneState(MusicState.Gameplay,2);retry.Schedule(7d);retry.Observe(7d+7*2.4d);
        Expect(retry.Section==ScoreSection.Body,"opening/body");
        retry.SetSceneState(MusicState.Gameplay,2);
        Expect(retry.Section==ScoreSection.Body,"same-chapter retry restarted music");
        int before=retry.LoopFrame;
        retry.SetSceneState(MusicState.Gameplay,3);
        Expect(retry.Section==ScoreSection.Opening && retry.LoopFrame==before,"chapter transition changed score phase");
        retry.Observe(7d+9*2.4d);retry.SetSceneState(MusicState.LevelSelect,3);
        retry.Observe(7d+13*2.4d);retry.SetSceneState(MusicState.Gameplay,3);
        Expect(retry.Section==ScoreSection.Opening,"new play session did not open");
        retry.Observe(7d+17*2.4d);
        Expect(retry.Section==ScoreSection.Body,"rebased chapter missed boundary");

        // The arc performs only arrangement weighting. It cannot bypass pause/win/menu precedence or
        // trigger contact cues; changes preserve the in-progress normalized gain vector before fading.
        for(int c=0;c<5;c++)
        for(int required=0;required<=8;required++)
        {
            int done=(1<<required)-1;
            ScoreMix opening=ScoreMix.For(MusicState.Gameplay,255,done,9,false,false,c);
            ScoreMix body=ScoreMix.For(MusicState.Gameplay,255,done,9,false,false,c,ScoreSection.Body);
            ScoreMix rest=ScoreMix.For(MusicState.Gameplay,255,done,9,false,false,c,ScoreSection.Rest);
            ScoreMix answer=ScoreMix.For(MusicState.Gameplay,255,done,9,false,false,c,ScoreSection.Return);
            Expect(rest.Clock<opening.Clock && rest.Clock<body.Clock &&
                rest.Room+rest.Clock+rest.Beacon < opening.Room+opening.Clock+opening.Beacon,"rest did not reduce pulse/bus");
            if(required==0) Expect(answer.Beacon>opening.Beacon,"return did not resolve brighter");
            foreach(var mode in new[]{MusicState.MainMenu,MusicState.LevelSelect,MusicState.Gameplay})
            for(int flags=0;flags<4;flags++)
            {
                if(mode==MusicState.Gameplay && flags==0) continue;
                ScoreMix x=ScoreMix.For(mode,255,done,9,(flags&1)!=0,(flags&2)!=0,c);
                ScoreMix y=ScoreMix.For(mode,255,done,9,(flags&1)!=0,(flags&2)!=0,c,ScoreSection.Rest);
                Expect(x.Room==y.Room && x.Clock==y.Clock && x.Beacon==y.Beacon,"section escaped mode override");
            }
            float[] stems={opening.Room,opening.Clock,opening.Beacon}, decks=new float[3];
            rest.Advance(stems,decks,-1,0f);
            Expect(stems[0]==opening.Room && stems[1]==opening.Clock && stems[2]==opening.Beacon,"boundary resets gain");
            float step=AudioValues.FadeWeight(1f/60f,AudioValues.FadeDefault);
            float previous=stems[1];
            for(int i=0;i<240;i++)
            {
                rest.Advance(stems,decks,-1,step);
                Expect(stems[1]<=previous+.000001f && stems[1]>=rest.Clock-.000001f,"non-monotonic transition");
                previous=stems[1];
            }
            Expect(Math.Abs(stems[1]-rest.Clock)<.0001f,"rest never reached target");
        }
        Console.WriteLine("PASS: 256 exact DSP bar boundaries (8 full arcs), device reschedule and same-/new-chapter behavior; 45 phase transitions + mode overrides.");
    }

    private static void CheckMixAndVoiceLaws()
    {
        int combinations=0; int[] moveCounts={0,6,16};
        for (int chapter=0; chapter<5; chapter++)
        for (int section=0; section<4; section++)
        for (int s=0; s<3; s++)
        for (int req=0; req<256; req++)
        for (int done=0; done<256; done++)
        for (int phase=0; phase<4; phase++)
        foreach (int moves in moveCounts)
        {
            var mix=ScoreMix.For((MusicState)s,req,done,moves,(phase&1)!=0,(phase&2)!=0,chapter,(ScoreSection)section);
            Expect(mix.Room>=0 && mix.Clock>=0 && mix.Beacon>=0 && mix.Room+mix.Clock+mix.Beacon<=1, "mix budget");
            combinations++;
        }
        for(int c=0;c<5;c++)
        {
            var intro=ScoreMix.For(MusicState.Gameplay,255,0,0,false,false,c);
            var finish=ScoreMix.For(MusicState.Gameplay,255,255,0,false,false,c);
            Expect(finish.Beacon>intro.Beacon+.10f,"missing chapter resolution");
            for(int other=c+1;other<5;other++)
            {
                var different=ScoreMix.For(MusicState.Gameplay,255,0,0,false,false,other);
                float distance=Math.Abs(different.Room-intro.Room)+Math.Abs(different.Clock-intro.Clock)+Math.Abs(different.Beacon-intro.Beacon);
                Expect(distance>.12f,"indistinguishable chapter profiles");
                var a=ScoreMix.For(MusicState.LevelSelect,0,0,0,false,false,c);
                var b=ScoreMix.For(MusicState.LevelSelect,0,0,0,false,false,other);
                Expect(Math.Abs(a.Room-b.Room)+Math.Abs(a.Clock-b.Clock)+Math.Abs(a.Beacon-b.Beacon)>.035f,"atlas preview missing");
            }
        }
        var early=ScoreMix.For(MusicState.Gameplay,7,0,2,false,false);
        var late=ScoreMix.For(MusicState.Gameplay,7,7,12,false,false);
        var pause=ScoreMix.For(MusicState.Gameplay,7,7,12,true,false);
        Expect(early.Beacon<late.Beacon && pause.Clock<early.Clock, "adaptive colour");
        float[] stems=new float[3], decks=new float[3];
        var rng=new Random(17);
        for (int i=0;i<100000;i++)
        {
            int deck=rng.Next(4)-1;
            var mix=ScoreMix.For((MusicState)rng.Next(3),7,rng.Next(8),i%16,i%7==0,i%9==0,rng.Next(5),(ScoreSection)rng.Next(4));
            double dt=(i%10==0)? .45 : rng.NextDouble()*.03;
            float t=AudioValues.FadeWeight((float)dt,AudioValues.FadeDefault);
            mix.Advance(stems,decks,deck,t);
            float sum=0;
            for(int j=0;j<3;j++) sum+=stems[j]+decks[j];
            Expect(sum>=0f && sum<=1.000001f,"rapid transition overflow");
        }
        // An instant return completely clears prior replacement lanes; a zero-time tick (a user's
        // live mute/slider refresh) must leave the crossfade envelope completely unchanged.
        early.Advance(stems,decks,-1,1f);
        for(int j=0;j<3;j++) Expect(Math.Abs(stems[j]-early.Weight(j))<.000001f && decks[j]==0,"instant switch");
        late.Advance(stems,decks,1,0f);
        for(int j=0;j<3;j++) Expect(Math.Abs(stems[j]-early.Weight(j))<.000001f && decks[j]==0,"zero tick changed ongoing fade");
        int[] p = new int[3]; double[] age={3,1,2}; int voiceCases=0;
        for (p[0]=0;p[0]<5;p[0]++) for(p[1]=0;p[1]<5;p[1]++) for(p[2]=0;p[2]<5;p[2]++)
        for(int mask=0;mask<8;mask++) for(int requested=0;requested<5;requested++)
        {
            int result=VoicePolicy.Choose(mask,requested,p,age);
            int expected=-1;
            for(int j=0;j<3;j++) if((mask&(1<<j))==0){expected=j;break;}
            if(expected<0)
                for(int j=0;j<3;j++)
                    if(p[j]<=requested && (expected<0 || p[j]<p[expected] ||
                        (p[j]==p[expected] && age[j]<age[expected]))) expected=j;
            Expect(result==expected,"voice policy");
            float scale=VoicePolicy.Scale(mask,p), weightSum=0;
            for(int j=0;j<3;j++) if((mask&(1<<j))!=0) weightSum+=VoicePolicy.Weight(p[j])*scale;
            Expect(weightSum>=0f && weightSum<=1.000001f,"concurrent SFX bound");
            voiceCases++;
        }
        float ceiling=ScoreMix.MusicGain+ScoreMix.SfxBusGain;
        Expect(ceiling<1,"bus headroom");
        Console.WriteLine($"PASS: {combinations:N0} mix states, 100,000 rapid interpolations, {voiceCases:N0} admissions; full-scale conservative ceiling {ceiling:F3}.");
    }

    private static void CheckHotPathAllocations(ClockworkBank bank)
    {
        var block=new float[ClockworkBank.ChunkSamples]; float[] stems=new float[3], decks=new float[3]; int[] p={0,2,1}; double[] age={0,1,2};
        int checksum=0; float sum=0; ScoreArc clock=default;clock.SetSceneState(MusicState.Gameplay,0);clock.Schedule(0);
        for(int warm=0;warm<2;warm++)
        {
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<100000;i++)
            {
                checksum+=VoicePolicy.Choose(i%8,i%5,p,age);
                clock.Observe(i*.016);
                var mix=ScoreMix.For(MusicState.Gameplay,7,i%8,i%9,false,false,i%5,clock.Section);
                mix.Advance(stems,decks,i%4-1,.082f);
                sum+=mix.Beacon+VoicePolicy.Scale(i%8,p)+stems[0];
            }
            for(int i=0;i<3;i++)
            {
                var r=bank.Open((SoundId)i);
                while(r.Read(block)>0) sum+=block[0];
            }
            long delta=GC.GetAllocatedBytesForCurrentThread()-before;
            if(warm>0) {Expect(delta==0,"pure policies/decoded blocks allocated "+delta);Console.WriteLine("PASS: 0 managed bytes over 100,000 warmed policy evaluations and three full chunked decodes.");}
        }
        GC.KeepAlive(checksum+(int)sum);
    }

    public static int Main(string[] args)
    {
        string file=args.Length>0 ? args[0] : Path.Combine(Environment.CurrentDirectory,"Assets/Audio/Resources/CubeShiftSound/contact-atlas.bytes");
        byte[] blob=File.ReadAllBytes(file);
        Expect(ClockworkBank.TryOpen(blob,out var bank),"could not load bank");
        RejectDamagedBanks(blob); CheckPcm(bank); CheckInputSanitation(); CheckArrangementClock(); CheckMixAndVoiceLaws(); CheckMono(bank); CheckHotPathAllocations(bank);
        return 0;
    }
}
