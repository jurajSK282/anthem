// Implemented by weapon behaviours so the WeaponSwitcher knows not to swap mid-attack.
public interface IWeaponBusy
{
    bool IsBusy { get; }
}
