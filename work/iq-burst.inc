/* BCM43455c0, 7.45.189, offline lab only. Fixed one-shot window.
 * No arbitrary address, register or playback control from host. */
case 612:
case 613:
case 614:
case 615:
case 616:
case 617:
case 618:
case 619:
case 620: {
    enum { N = 96, FIRST = 0xb000 - N, LAST = 0xafff };
    const uint16 tap = cmd==620 ? 0 : 0x11 + 4*((cmd-612)&3);
    volatile struct d11regs *r = wlc->regs;
    uint32 *p = (uint32 *)arg;
    uint16 sel, adc, pos, i;
    uint32 ptr;
    if (!r || !wlc->hw->up || len != (8 + 2*N)*4) break;
    for (i=0; i<8+2*N; ++i) p[i]=0;
    p[0]=0x31425149;
    wlc_suspend_mac_and_wait(wlc);
/* Avoid byte stores from packed fields on MMIO. */
#define HW16(off) (*(volatile uint16 *)((uint32)r+(off)))
#define HW32(off) (*(volatile uint32 *)((uint32)r+(off)))
    p[1]=HW16(0xb2e);
    p[2]=HW16(0x552);
    p[3]=HW16(0x554);
    if (!p[1] && !p[2] && p[3]==LAST && !HW16(0x538)
        && !(r->maccontrol & 1)) {
        sel=HW16(0x3fc);
        HW16(0x3fc)=0x467;
        adc=HW16(0x3fe);
        p[4]=adc;
        if (!adc) {
            ptr=HW32(0x130);
            HW32(0x130)=FIRST*4;
            for (i=0;i<N;i++) p[8+N+i]=HW32(0x134);
            HW32(0x130)=FIRST*4;
            for (i=0;i<N;i++) HW32(0x134)=0x5ac30000u+i;
            HW32(0x130)=FIRST*4;
            for (i=0;i<N;i++) if (HW32(0x134)==0x5ac30000u+i) p[1]++;
            HW16(0x552)=FIRST;
            HW16(0x3fc)=0x467;
            HW16(0x3fe)=tap;
            HW16(0x3fc)=0x467;
            p[5]=HW16(0x3fe);
            if (p[1]==N && p[5]==tap && HW16(0x552)==FIRST) {
                if (cmd>=616) p[4]=HW32(0x180);
                HW16(0xb2e)=5;
                for (i=0;i<2048;i++) {
                    pos=HW16(0x556);
                    if (pos==LAST) break;
                }
                HW16(0xb2e)=0;
                p[6]=pos;
                p[7]=i;
            }
            HW16(0x3fc)=0x467;
            HW16(0x3fe)=adc;
            HW16(0x552)=0;
            if (p[6]==LAST) {
                HW32(0x130)=FIRST*4;
                for (i=0;i<N;i++) {
                    uint32 v=HW32(0x134);
                    p[8+i]=v;
                    if (v==0x5ac30000u+i) p[2]++;
                }
                /* Re-read in reverse with explicit addressing. */
                for (i=N;i>0;i--) {
                    HW32(0x130)=(FIRST+i-1)*4;
                    if (HW32(0x134)!=p[7+i]) p[7]|=0x40000000u;
                }
            }
            HW32(0x130)=FIRST*4;
            for (i=0;i<N;i++) {
                HW32(0x134)=p[8+N+i];
            }
            HW32(0x130)=FIRST*4;
            for (i=0;i<N;i++) {
                if (HW32(0x134)!=p[8+N+i]) p[7]|=0x80000000u;
                p[8+N+i]=0;
            }
            HW32(0x130)=ptr;
        }
        HW16(0x3fc)=sel;
    }
#undef HW16
#undef HW32
    wlc_enable_mac(wlc);
    ret=IOCTL_SUCCESS;
    break;
}
