#!/usr/bin/bash
# Turns the image into one that starts from a USB stick and shows the installer. The steps for a live system follow
# Bazzite's own ISO (Apache 2.0, github.com/ublue-os/bazzite).
set -exo pipefail
: "${IMAGE:?}"
mkdir -p "$(realpath /root)"
mount -o remount,rw /proc/sys || true

# ---- What gets installed. Files that are the same as in the running system take no more room on the stick.
if mountpoint -q /usr/lib/containers/storage; then
    podman save --format oci-archive "$IMAGE" | podman load --storage-opt additionalimagestore=''
else
    podman pull "$IMAGE"
fi
podman images

# ---- A user who sees only the installer, and may start it
touch /etc/launchr-live
useradd --create-home --uid 1000 --groups wheel --shell /bin/bash player
passwd --delete player
echo 'player ALL=(ALL) NOPASSWD: ALL' > /etc/sudoers.d/launchr-live
chmod 440 /etc/sudoers.d/launchr-live
mkdir -p /etc/sddm.conf.d /var/lib/launchr/{requests,updates,packs}
printf '[Autologin]\nUser=player\nSession=launchr.desktop\nRelogin=true\n' > /etc/sddm.conf.d/zz-holo-autologin.conf
install -m 755 /src/launchr-install /usr/libexec/launchr-install
install -m 644 /src/launchr-live.service /usr/lib/systemd/system/launchr-live.service
systemctl enable launchr-live.service

for s in launchr-user.service launchr-boot.service launchr-update.timer launchr-update.path bazzite-autologin.service \
    rpm-ostree-countme.service tailscaled.service bazzite-hardware-setup.service ublue-hardware-setup.service \
    bootloader-update.service brew-upgrade.timer brew-update.timer brew-setup.service rpm-ostreed-automatic.timer uupd.timer \
    ublue-guest-user.service ublue-os-media-automount.service ublue-system-setup.service bazzite-flatpak-manager.service \
    ublue-flatpak-manager.service flatpak-add-fedora-repos.service greenboot-set-rollback-trigger.service \
    greenboot-healthcheck.service input-remapper.service switcheroo-control.service check-sb-key.service; do
    systemctl disable "$s" 2>/dev/null || true
done
for s in podman-auto-update.timer bazzite-user-setup.service ublue-user-setup.service bazzite-dynamic-fixes.service ntfs-nag.service; do
    systemctl --global disable "$s" 2>/dev/null || true
done
# No sleep in the middle of an installation.
systemctl mask sleep.target suspend.target hibernate.target hybrid-sleep.target

# ---- Starting from a stick
dnf5 -y install dracut-live grub2-efi-x64-cdboot
kernel=$(kernel-install list --json pretty | jq -r '.[] | select(.has_kernel == true) | .version' | head -n 1)
DRACUT_NO_XATTR=1 dracut -v --force --zstd --reproducible --no-hostonly --add "dmsquash-live dmsquash-live-autooverlay" \
    "/usr/lib/modules/$kernel/initramfs.img" "$kernel" > /dev/null
mkdir -p /boot/efi
cp -av /usr/lib/efi/*/*/EFI /boot/efi/
cp -av /boot/efi/EFI/fedora/mmx64.efi /boot/efi/EFI/BOOT/mmx64.efi
cp -av /boot/efi/EFI/fedora/grubx64.efi /boot/efi/EFI/BOOT/fbx64.efi
mkdir -p /usr/lib/bootc-image-builder
cp /src/iso.yaml /usr/lib/bootc-image-builder/iso.yaml

rm -f /etc/localtime; systemd-firstboot --timezone UTC || true
rm -rf /var/tmp; mkdir /var/tmp
cat > /etc/systemd/system/var-tmp.mount <<'U'
[Unit]
Description=Room for temporary files
[Mount]
What=tmpfs
Where=/var/tmp
Type=tmpfs
Options=size=50%%,nr_inodes=1m
[Install]
WantedBy=local-fs.target
U
systemctl enable var-tmp.mount
rm -rf /mnt; mkdir /mnt
dnf5 clean all
rm -rf /var/log/dnf*
