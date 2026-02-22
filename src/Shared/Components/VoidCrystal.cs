namespace Shared.Components
{
    public struct VoidCrystal
    {
        public float MaxHealth;
        public float CurrentHealth;
        public int TeamId;  // 0 = RED's crystal, 1 = BLUE's crystal
        public bool IsMainCrystal;  // Main "Ancient" crystal that must be destroyed to win
        public bool IsVulnerable;   // Main crystal becomes vulnerable after outer crystals destroyed
        public string TeamName => TeamId == 0 ? "RED" : "BLUE";

        public VoidCrystal(float health, int teamId = 0, bool isMain = false)
        {
            MaxHealth = health;
            CurrentHealth = health;
            TeamId = teamId;
            IsMainCrystal = isMain;
            IsVulnerable = !isMain; // Outer crystals are always vulnerable, main starts invulnerable
        }
    }
}
