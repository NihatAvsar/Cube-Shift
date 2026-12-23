namespace CubeShift.Core
{
    /// <summary>Ten static room looks, one per five campaign stages. Only the non-walkable
    /// backdrop, edge ink and neutral fill change; the six face/tile identities never do.</summary>
    public readonly struct AtlasLightPass
    {
        public readonly byte Red, Green, Blue;
        public readonly bool Late;
        private AtlasLightPass(byte r, byte g, byte b, bool late)
        { Red = r; Green = g; Blue = b; Late = late; }

        private static readonly AtlasLightPass[] Looks = {
            new(17,35,40,false), new(20,47,46,true), // Relay Yard: dusk to verdigris
            new(37,31,25,false), new(48,37,27,true), // Switchworks: iron to amber
            new(31,26,42,false), new(42,31,54,true), // Prism Exchange: dusk to violet
            new(19,34,45,false), new(23,44,59,true), // Glassway: slate to blue glass
            new(39,26,34,false), new(51,31,40,true)  // Last Light: cinder to rose
        };
        public static AtlasLightPass For(int stage)
        {
            // Clamp before subtraction (including int.MinValue for diagnostic scenes).
            int n=stage<1?1:stage>50?50:stage;
            return Looks[(n-1)/5];
        }
    }
}
