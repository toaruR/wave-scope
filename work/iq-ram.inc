/* Memory-only test. Never program playback, TX, RF, or PLL registers.
 * Reuse the window storage and readback cursor. Fixed region only. */
static uint32 staged=0;
if (cmd==650 || cmd==651) {
    enum { WORDS=2688, BASE=END-WORDS };
    _Static_assert((int)RESERVE>=(int)WORDS,"incompatible capture build");
    if (frame || count || o[1]!=staged || o[0]!=0x514d4152) break;
    if (cmd==650) {
        if (staged+PAGE>WORDS) break;
        for (i=0;i<PAGE;i++) extra[staged+i]=o[12+i];
        staged+=PAGE;
        o[0]=0x52414d31;
        o[1]=staged;
        ret=IOCTL_SUCCESS;
        break;
    }
    if (staged!=WORDS) break;
    staged=0;
    frame=mallocz(WORDS*4);
    if (!frame) break;
    for(i=0;i<PAGE+12;i++) o[i]=0;
    o[0]=0x52414d32;
    o[1]=++serial;
    o[2]=1;
    ret=IOCTL_SUCCESS;
#define RAM32(off) (*(volatile uint32 *)((uint32)r+(off)))
#define CTRL (*(volatile uint16 *)((uint32)r+0xb2e))
    wlc_suspend_mac_and_wait(wlc);
    if (!(RAM32(0x120)&1) && CTRL==0) {
        oldptr=RAM32(0x130);
        RAM32(0x130)=BASE*4;
        for(i=0;i<WORDS;i++) frame[i]=RAM32(0x134);
        RAM32(0x130)=BASE*4;
        for(i=0;i<WORDS;i++) RAM32(0x134)=extra[i];
        RAM32(0x130)=BASE*4;
        for(i=0;i<WORDS;i++) {
            uint32 v=RAM32(0x134);
            if(v!=extra[i]) o[4]++;
            extra[i]=v;
        }
        RAM32(0x130)=BASE*4;
        for(i=0;i<WORDS;i++) RAM32(0x134)=frame[i];
        RAM32(0x130)=BASE*4;
        for(i=0;i<WORDS;i++) if(RAM32(0x134)!=frame[i]) o[5]++;
        RAM32(0x130)=oldptr;
        o[6]=CTRL;
        o[2]=(o[4] || o[5] || o[6]) ? 2 : 0;
    }
    if(!o[5] && !o[6]) wlc_enable_mac(wlc);
    if(o[2]) { free(frame); frame=0; }
    else { cursor=0; count=o[3]=WORDS; }
#undef CTRL
#undef RAM32
    break;
}
staged=0;
