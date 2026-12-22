/* Read only the 20691 fields used by the 7.45.189 channel routine. */
case 640: {
    const uint16 ids[]={44,54,55,24,25,57,166,29,30,32,27,28,165,188,85,88,173,106,112};
    volatile struct d11regs *r=wlc->regs;
    uint16 *o=(uint16 *)arg, old,i;
    if(!r || !wlc->hw->up || len!=48) break;
    wlc_suspend_mac_and_wait(wlc);
#define R16(off) (*(volatile uint16 *)((uint32)r+(off)))
    old=R16(0x3d8);
    o[0]=0x5149;
    o[1]=wlc->band->radioid;
    o[2]=wlc->band->phyrev;
    uint32 pi=(uint32)wlc->band->pi;
    o[3]=pi>=0x198000 && pi<0x25ff00 && !(pi&3) && *(uint32 *)(pi+0xe8)==(uint32)r;
    o[4]=o[3] ? *(uint16 *)(pi+0xf6) : 0;
    for(i=0;i<19;i++) {
        R16(0x3d8)=ids[i];
        o[5+i]=R16(0x3da);
    }
    R16(0x3d8)=old;
#undef R16
    wlc_enable_mac(wlc);
    ret=IOCTL_SUCCESS;
    break;
}
