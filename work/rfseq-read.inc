/* BCM43455c0 7.45.189 only. No caller-selected table, offset or operation. */
case 631: {
    typedef void (*read_table_t)(void *, uint32, uint32, uint32, uint32, void *);
    read_table_t read_table = (read_table_t)0x1d4211;
    uint16 *out = (uint16 *)arg;
    unsigned int i;
    if (!arg || len != 48 || !wlc->hw || !wlc->hw->up || !wlc->band ||
        !wlc->band->pi || wlc->band->radioid != 0x30b || wlc->band->phyrev != 20)
        break;
    for (i=0;i<24;i++) out[i]=0xa55a;
    read_table(wlc->band->pi,7,16,0,16,out+8);
    out[0]=0x5253; out[1]=1; out[2]=7; out[3]=16;
    out[4]=wlc->band->radioid; out[5]=wlc->band->phyrev;
    out[6]=16; out[7]=0;
    ret=IOCTL_SUCCESS;
    break;
}
