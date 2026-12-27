using UnityEngine;

namespace PEETA.ProtectionMachineGuards
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class PMGStartupBuzzer : MonoBehaviour
    {
        public AudioClip startupBuzzer;
        [Range(0f,1f)] public float volume = .45f;
        [Min(.05f)] public float minDistance = .7f;
        [Min(1f)] public float maxDistance = 12f;
        private AudioSource source;
        private AudioClip generatedClip;
        public float Duration => startupBuzzer ? startupBuzzer.length : 1.25f;
        private void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false; source.loop = false;
            source.spatialBlend = 1f; source.volume = volume;
            source.minDistance = minDistance; source.maxDistance = Mathf.Max(maxDistance, minDistance+.1f);
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            if (!startupBuzzer) { generatedClip=MakeClip(); startupBuzzer=generatedClip; }
        }
        public void PlayWarning()
        {
            if (!source || !startupBuzzer) return;
            source.Stop(); source.clip = startupBuzzer; source.Play();
        }
        public void CancelWarning() { if (source) source.Stop(); }
        private void OnDestroy() { if (generatedClip) Destroy(generatedClip); }
        private static AudioClip MakeClip()
        {
            const int rate=44100; const float duration=1.25f;
            float[] samples=new float[Mathf.RoundToInt(rate*duration)];
            for(int i=0;i<samples.Length;i++)
            {
                float t=(float)i/rate;
                int p=Mathf.FloorToInt(t/.42f); float u=t-p*.42f;
                if(p>=3 || u>=.26f) continue;
                float env=Mathf.Clamp01(u/.012f)*Mathf.Clamp01((.26f-u)/.018f);
                float x=2*Mathf.PI*880f*u;
                samples[i]=.30f*env*(Mathf.Sin(x)+.28f*Mathf.Sin(3*x)+.12f*Mathf.Sin(5*x));
            }
            var clip=AudioClip.Create("PMG_IndustrialStartWarning",samples.Length,1,rate,false); clip.SetData(samples,0); return clip;
        }
    }
}
