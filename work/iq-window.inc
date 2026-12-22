/* BCM43455c0 7.45.189. Lab only, disconnected STA. Each request is
 * bounded; no buffer addresses or register values are accepted from host. */
case 630: case 631: case 632: case 633: case 634:
#ifdef IQ_RAM_TEST
case 650: case 651:
#endif
#ifdef RX_PLL_TEST
case 641: case 642: case 643: case 644: case 645:
case 646: case 647: case 648: case 649:
#endif
case 637: case 638: {
    static uint32 *frame = 0;
    static uint32 count = 0, cursor = 0, serial = 0;
    const uint16 sizes[] = {768,3072,6144,9024,11520};
    volatile struct d11regs *r = wlc->regs;
    uint32 *o = (uint32 *)arg;
#ifdef RX_PLL_TEST
    enum { END = 0xb000, PAGE = 192, RESERVE = 2112 };
    uint16 restore_failed=0;
#else
    enum { END = 0xb000, PAGE = 192, RESERVE = 2880 };
#endif
    static uint32 extra[RESERVE];
#define SAVED(k) ((k)<RESERVE ? extra[(k)] : frame[(k)-RESERVE])
    static uint32 scratch[PAGE];
    uint32 n, first, i, oldptr, j;
    uint16 selector;
    if (!r || !wlc->hw->up || len != (PAGE+12)*4) break;
#ifdef IQ_RAM_TEST
    #include "iq-ram.inc"
#endif
    for (i=0; i<PAGE+12; ++i) o[i]=0;
    ret=IOCTL_SUCCESS;
    o[0]=0x31575149;
    o[1]=serial;
    if (cmd==637) {
        if (!frame || cursor+PAGE>count) { o[2]=9; break; }
        o[3]=count;
        o[4]=cursor;
        for (i=0;i<PAGE;i++) o[12+i]=SAVED(cursor+i);
        cursor+=PAGE;
        if (cursor==count) { free(frame); frame=0; count=0; }
        break;
    }
    if (frame) { free(frame); frame=0; }
    count=cursor=0;
    if (cmd==638) break;
    n=cmd>=641 ? 9024 : sizes[cmd-630];
    first=END-n;
    o[1]=++serial;
    o[3]=n;
    frame=mallocz(n>RESERVE ? (n-RESERVE)*4 : 4);
    if (!frame) { o[2]=1; break; }
#define W16(off) (*(volatile uint16 *)((uint32)r+(off)))
#define W32(off) (*(volatile uint32 *)((uint32)r+(off)))
    wlc_suspend_mac_and_wait(wlc);
    o[2]=3;
    if (!(W32(0x120)&1) && !W16(0xb2e) && !W16(0x552) &&
        W16(0x554)==END-1 && !W16(0x538)) {
        selector=W16(0x3fc);
        W16(0x3fc)=0x467;
        if (!W16(0x3fe)) {
            oldptr=W32(0x130);
            W32(0x130)=first*4;
            for(i=0;i<n;i++) {
                if(i<RESERVE) extra[i]=W32(0x134);
                else frame[i-RESERVE]=W32(0x134);
            }
            W32(0x130)=first*4;
            for(i=0;i<n;i++) W32(0x134)=0x5ac30000u+i;
            W32(0x130)=first*4;
            for(i=0;i<n;i++) if(W32(0x134)==0x5ac30000u+i) o[8]++;
#ifdef RX_PLL_TEST
            #include "rx-pll.inc"
#endif
            W16(0x552)=first;
            W16(0x3fc)=0x467;
            W16(0x3fe)=0x11;
            W16(0x3fc)=0x467;
            o[2]=4;
            if(o[8]==n && W16(0x3fe)==0x11 && W16(0x552)==first && !o[19]) {
                o[4]=W32(0x180);
                W16(0xb2e)=5;
                for(i=0;i<32768;i++) {
                    o[6]=W16(0x556);
                    if(o[6]==END-1 && i>0) break;
                }
                W16(0xb2e)=0;
                o[5]=W32(0x180);
                o[7]=i;
                o[2]=i==32768 ? 5 : 0;
            }
            W16(0x3fc)=0x467;
            W16(0x3fe)=0;
            W16(0x552)=0;
#ifdef RX_PLL_TEST
            if(changed) {
                for(i=0;i<5;i++) {
                    W16(0x3d8)=ids[i];
                    W16(0x3da)=saved[i] & (i ? 0xffff : 0x1fff);
                }
                calibrate(pi);
                udelay(120);
                for(i=0;i<5;i++) {
                    W16(0x3d8)=ids[i];
                    if(W16(0x3da)!=saved[i]) restore_failed=1;
                }
                W16(0x3d8)=57;
                o[20]=W16(0x3da);
                if(o[20]!=1) restore_failed=1;
                W16(0x3d8)=oldradio;
            }
#endif
            /* Each page changes ownership only after its backup was restored. */
            for(j=0;j<n;j+=PAGE) {
                W32(0x130)=(first+j)*4;
                for(i=0;i<PAGE;i++) {
                    scratch[i]=W32(0x134);
                    if(scratch[i]==0x5ac30000u+j+i) o[9]++;
                }
                W32(0x130)=(first+j)*4;
                for(i=0;i<PAGE;i++) W32(0x134)=SAVED(j+i);
                W32(0x130)=(first+j)*4;
                for(i=0;i<PAGE;i++) {
                    if(W32(0x134)!=SAVED(j+i)) o[10]++;
                    if(j+i<RESERVE) extra[j+i]=scratch[i];
                    else frame[j+i-RESERVE]=scratch[i];
                }
            }
            if(!o[2] && o[9]) o[2]=6;
            if(o[10]) o[2]=7;
            W32(0x130)=oldptr;
        }
        W16(0x3fc)=selector;
    }
#ifdef RX_PLL_TEST
    if(restore_failed) o[2]=10;
    else
#endif
    wlc_enable_mac(wlc);
    o[11]=W32(0x180);
#undef W16
#undef W32
#undef SAVED
    if(o[2]) { free(frame); frame=0; }
    else count=n;
    break;
}
