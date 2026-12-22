/* Included only inside a suspended MAC window, 43455c0 7.45.189 only.
 * No persistent table edits. Never resume the MAC on a restore error. */
const uint16 ids[]={44,54,55,24,25};
const uint16 base[]={0x2e51,0xc3,0x7b35,0x30d,0xecd5};
const uint16 settings[][5]={
    {0xe49,0xc3,0x1488,0x30c,0x5223}, /* 2432 */
    {0xe57,0xc3,0xe1e1,0x30f,0x8787}, /* 2442 */
    {0xefb,0xcc,0x97f5,0x332,0x5fd4}, /* 2550.6 */
    {0xf11,0xcd,0xbfa8,0x336,0xfea1}, /* 2565 */
    {0xf2f,0xcf,0x5a5a,0x33d,0x6969}, /* 2585 */
    {0xf4d,0xd0,0xf50c,0x343,0xd431}, /* 2605 */
    {0xf5b,0xd1,0xc265,0x347,0x0995}, /* 2615 */
    {0xf6b,0xd2,0x8fbe,0x34a,0x3ef9}, /* 2625 */
    {0xf79,0xd3,0x5d17,0x34d,0x745d}, /* 2635 */
};
uint16 saved[5], changed=0, oldradio=0;
uint32 pi=(uint32)wlc->band->pi;
void (*calibrate)(uint32)=(void (*)(uint32))0x1d0f39;
if(cmd>=641) {
    o[12]=cmd;
    o[19]=1;
    if(pi>=0x198000 && pi<0x25ff00 && !(pi&3) &&
       *(uint32 *)(pi+0xe8)==(uint32)r && *(uint16 *)(pi+0xf6)==0x1006 &&
       wlc->band->radioid==0x30b && wlc->band->phyrev==20 && o[8]==n) {
        oldradio=W16(0x3d8);
        for(i=0;i<5;i++) {
            W16(0x3d8)=ids[i];
            saved[i]=W16(0x3da);
            if(saved[i]!=base[i]) break;
        }
        W16(0x3d8)=57;
        if(i==5 && W16(0x3da)==1 && !(W32(0x120)&1)) {
            changed=1;
            for(i=0;i<5;i++) {
                W16(0x3d8)=ids[i];
                W16(0x3da)=settings[cmd-641][i];
            }
            calibrate(pi);
            udelay(120);
            W16(0x3d8)=57;
            o[18]=W16(0x3da);
            o[19]=o[18]!=1;
            for(i=0;i<5;i++) {
                W16(0x3d8)=ids[i];
                o[13+i]=W16(0x3da);
                if(o[13+i]!=(settings[cmd-641][i] | (i ? 0 : 0x2000))) o[19]=1;
            }
        }
        W16(0x3d8)=oldradio;
    }
}
