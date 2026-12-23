namespace CubeShift.LevelDesign
{
    public static class RequiredCubeFaceRules
    {
        /// <summary>Compare the face after the roll. Any is a wildcard, not a cube face.</summary>
        public static bool Matches(this RequiredCubeFace required, CubeShift.Player.CubeFace actual)
        {
            return required == RequiredCubeFace.Any || (required switch
            {
                RequiredCubeFace.White => actual == CubeShift.Player.CubeFace.White,
                RequiredCubeFace.Blue => actual == CubeShift.Player.CubeFace.Blue,
                RequiredCubeFace.Red => actual == CubeShift.Player.CubeFace.Red,
                RequiredCubeFace.Yellow => actual == CubeShift.Player.CubeFace.Yellow,
                RequiredCubeFace.Green => actual == CubeShift.Player.CubeFace.Green,
                RequiredCubeFace.Purple => actual == CubeShift.Player.CubeFace.Purple,
                _ => false
            });
        }
    }

    public enum RequiredCubeFace
    {
        Any,
        White,
        Blue,
        Red,
        Yellow,
        Green,
        Purple
    }

    public enum PlateActivationMode
    {
        ActivateOnly,
        DeactivateOnly,
        Toggle
    }
}
