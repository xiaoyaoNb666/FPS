using UnityEngine;

public class RaycastWeapon : WeaponBase
{
    [SerializeField] private GameObject weaponMesh;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private Transform firePoint;
    [SerializeField] private LayerMask hitMask;

    protected override void OnFire()
    {
        if (config.muzzleFlashPrefab)
        {
            var muzzleFlashRot = Quaternion.LookRotation(-muzzlePoint.forward);
            var go = Instantiate(config.muzzleFlashPrefab,  muzzlePoint.position, muzzleFlashRot);
            Destroy(go, 1f);
        }

        if (Physics.Raycast(firePoint.position, firePoint.forward, out RaycastHit hit, config.range, hitMask))
        {
            IDamageable damageable = hit.collider.GetComponent<IDamageable>();

            // 若命中的是异地联网的远程玩家，改由网络 RPC 在所有端统一扣血（本地也会执行到）
            bool handledByNetwork = false;
            var net = GameCore.Net.NetManager.Instance;
            if (net != null) handledByNetwork = net.TryNetworkDamage(hit.collider, config.damage);

            if (damageable != null && !handledByNetwork)
            {
                damageable.TakeDamage(config.damage);
            }

            Debug.Log("Raycast hit: " + hit.collider.name);
        }

    }
}
