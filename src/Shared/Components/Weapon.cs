using System.Numerics;

namespace Shared.Components
{
    public struct Weapon
    {
        public WeaponType Type;
        public float Range;
        public float Damage;
        public float FireRate; // Seconds between shots
        public float Cooldown; // Current timer
        public float ProjectileSpeed;
        public int AmmoCount;    // Remaining salvos (-1 = unlimited)
        public int MaxAmmo;      // Starting ammo count

        public Weapon(WeaponType type, float range, float damage, float fireRate, float projectileSpeed, int ammo = -1)
        {
            Type = type;
            Range = range;
            Damage = damage;
            FireRate = fireRate;
            Cooldown = 0;
            ProjectileSpeed = projectileSpeed;
            AmmoCount = ammo;
            MaxAmmo = ammo;
        }
    }
}
