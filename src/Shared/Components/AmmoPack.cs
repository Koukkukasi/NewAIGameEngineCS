namespace Shared.Components
{
    public struct AmmoPack
    {
        public int AmmoAmount;
        public float RespawnTime;
        public bool IsAvailable;
        public float TimeToRespawn;

        public AmmoPack(int ammoAmount = 20, float respawnTime = 10.0f)
        {
            AmmoAmount = ammoAmount;
            RespawnTime = respawnTime;
            IsAvailable = true;
            TimeToRespawn = 0;
        }
    }
}
