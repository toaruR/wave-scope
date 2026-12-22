/* BCM43455c0 7.45.189 only. Insert into wlc_ioctl_hook's switch.
 * Read-only snapshot, not samples. Refuse layout drift at build time. */
case 611: {
    volatile struct d11regs *r = wlc->regs;
    uint16 *out = (uint16 *)arg;
#define CHECK_REG(name, off) _Static_assert(__builtin_offsetof(struct d11regs, u.d11acregs.name) == off, #name)
    CHECK_REG(SampleCollectPlayCtrl, 0xb2e);
    CHECK_REG(SampleCollectStartPtr, 0x552);
    CHECK_REG(SampleCollectStopPtr, 0x554);
    CHECK_REG(SampleCollectCurPtr, 0x556);
    CHECK_REG(SampleCollectPlayPtrHigh, 0x538);
    CHECK_REG(SampleCollectCurPtrHigh, 0x53a);
#undef CHECK_REG
    if (!r || !wlc->hw->up || len != 16) break;
    out[0] = 0x5149;
    out[1] = 1;
    out[2] = r->u.d11acregs.SampleCollectPlayCtrl;
    out[3] = r->u.d11acregs.SampleCollectStartPtr;
    out[4] = r->u.d11acregs.SampleCollectStopPtr;
    out[5] = r->u.d11acregs.SampleCollectCurPtr;
    out[6] = r->u.d11acregs.SampleCollectPlayPtrHigh;
    out[7] = r->u.d11acregs.SampleCollectCurPtrHigh;
    ret = IOCTL_SUCCESS;
    break;
}
