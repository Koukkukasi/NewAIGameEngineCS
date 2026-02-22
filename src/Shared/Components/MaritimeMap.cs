namespace Shared.Components
{
    public enum TileType
    {
        Water = 0,
        Island = 1,
        Minefield = 4 // Repurpose Lava
    }

    public struct MaritimeMap
    {
        public bool IsActive;

        public MaritimeMap(bool isActive)
        {
            IsActive = isActive;
        }
    }
}
