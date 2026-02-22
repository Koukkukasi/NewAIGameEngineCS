namespace Shared.Components
{
    public struct HealthPack
    {
        public float RestoreAmount;
        public float RespawnTime;
        public bool IsAvailable;
        public float TimeToRespawn;

        public HealthPack(float restoreAmount = 25.0f, float respawnTime = 10.0f)
        {
            RestoreAmount = restoreAmount;
            RespawnTime = respawnTime;
            IsAvailable = true;
            TimeToRespawn = 0;
        }
    }
}
