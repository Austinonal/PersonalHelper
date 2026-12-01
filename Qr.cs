using System;
using System.Text;

// Minimal QR Code encoder: byte mode, error correction L, versions 1-6 (up to 134 bytes), best of the 8 masks.
// Enough for a LAN link; follows the layout of Nayuki's reference implementation.
static class Qr {
    static readonly int[] DataWords={0,19,34,55,80,108,136},EcWords={0,7,10,15,20,26,18},Blocks={0,1,1,1,1,1,2};
    public static bool[,] Encode(string text){
        byte[] data=Encoding.UTF8.GetBytes(text);int version=1;
        while(version<=6&&data.Length>DataWords[version]-2)version++;
        if(version>6)throw new ArgumentException("ลิงก์ยาวเกินกว่าจะทำ QR");
        int size=17+4*version;var dark=new bool[size,size];var fixedCell=new bool[size,size];
        Action<int,int,bool> set=(x,y,on)=>{dark[y,x]=on;fixedCell[y,x]=true;};
        for(int i=0;i<size;i++){set(6,i,i%2==0);set(i,6,i%2==0);}
        foreach(var c in new[]{new[]{3,3},new[]{size-4,3},new[]{3,size-4}})
            for(int dy=-4;dy<=4;dy++)for(int dx=-4;dx<=4;dx++){int x=c[0]+dx,y=c[1]+dy,d=Math.Max(Math.Abs(dx),Math.Abs(dy));if(x>=0&&x<size&&y>=0&&y<size)set(x,y,d!=2&&d!=4);}
        if(version>1){int a=size-7;for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)set(a+dx,a+dy,Math.Max(Math.Abs(dx),Math.Abs(dy))!=1);}
        Format(dark,fixedCell,size,0);
        byte[] words=Codewords(data,version);
        int bit=0;
        for(int right=size-1;right>=1;right-=2){
            if(right==6)right=5;
            for(int vert=0;vert<size;vert++)for(int j=0;j<2;j++){
                int x=right-j;bool upward=((right+1)&2)==0;int y=upward?size-1-vert:vert;
                if(!fixedCell[y,x]&&bit<words.Length*8){dark[y,x]=((words[bit>>3]>>(7-(bit&7)))&1)!=0;bit++;}
            }
        }
        int best=0;long bestScore=long.MaxValue;
        for(int m=0;m<8;m++){Mask(dark,fixedCell,size,m);Format(dark,fixedCell,size,m);long s=Penalty(dark,size);if(s<bestScore){bestScore=s;best=m;}Mask(dark,fixedCell,size,m);}
        Mask(dark,fixedCell,size,best);Format(dark,fixedCell,size,best);
        return dark;
    }
    static byte[] Codewords(byte[] data,int version){
        int capacity=DataWords[version];var bits=new System.Collections.Generic.List<bool>();
        Action<int,int> put=(value,count)=>{for(int i=count-1;i>=0;i--)bits.Add(((value>>i)&1)!=0);};
        put(4,4);put(data.Length,8);foreach(byte b in data)put(b,8);
        put(0,Math.Min(4,capacity*8-bits.Count));while(bits.Count%8!=0)bits.Add(false);
        for(int pad=0xEC;bits.Count<capacity*8;pad^=0xEC^0x11)put(pad,8);
        var raw=new byte[capacity];for(int i=0;i<bits.Count;i++)if(bits[i])raw[i>>3]|=(byte)(0x80>>(i&7));
        int blocks=Blocks[version],per=capacity/blocks,ec=EcWords[version];
        var dataBlocks=new byte[blocks][];var ecBlocks=new byte[blocks][];
        for(int b=0;b<blocks;b++){dataBlocks[b]=new byte[per];Array.Copy(raw,b*per,dataBlocks[b],0,per);ecBlocks[b]=Remainder(dataBlocks[b],ec);}
        var result=new byte[capacity+ec*blocks];int k=0;
        for(int i=0;i<per;i++)for(int b=0;b<blocks;b++)result[k++]=dataBlocks[b][i];
        for(int i=0;i<ec;i++)for(int b=0;b<blocks;b++)result[k++]=ecBlocks[b][i];
        return result;
    }
    static int Multiply(int x,int y){int z=0;for(int i=7;i>=0;i--){z=(z<<1)^((z>>7)*0x11D);z^=((y>>i)&1)*x;}return z;}
    static byte[] Remainder(byte[] data,int degree){
        var divisor=new byte[degree];divisor[degree-1]=1;int root=1;
        for(int i=0;i<degree;i++){
            for(int j=0;j<degree;j++){divisor[j]=(byte)Multiply(divisor[j],root);if(j+1<degree)divisor[j]^=divisor[j+1];}
            root=Multiply(root,2);
        }
        var result=new byte[degree];
        foreach(byte b in data){
            int factor=b^result[0];Array.Copy(result,1,result,0,degree-1);result[degree-1]=0;
            for(int i=0;i<degree;i++)result[i]^=(byte)Multiply(divisor[i],factor);
        }
        return result;
    }
    static void Mask(bool[,] dark,bool[,] fixedCell,int size,int m){
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            if(fixedCell[y,x])continue;bool flip;
            switch(m){
                case 0:flip=(x+y)%2==0;break;case 1:flip=y%2==0;break;case 2:flip=x%3==0;break;case 3:flip=(x+y)%3==0;break;
                case 4:flip=(x/3+y/2)%2==0;break;case 5:flip=x*y%2+x*y%3==0;break;case 6:flip=(x*y%2+x*y%3)%2==0;break;default:flip=((x+y)%2+x*y%3)%2==0;break;
            }
            if(flip)dark[y,x]=!dark[y,x];
        }
    }
    static void Format(bool[,] dark,bool[,] fixedCell,int size,int mask){
        int data=1<<3|mask,rem=data;for(int i=0;i<10;i++)rem=(rem<<1)^((rem>>9)*0x537);
        int bits=(data<<10|rem)^0x5412;
        Action<int,int,int> put=(x,y,i)=>{dark[y,x]=((bits>>i)&1)!=0;fixedCell[y,x]=true;};
        for(int i=0;i<=5;i++)put(8,i,i);
        put(8,7,6);put(8,8,7);put(7,8,8);
        for(int i=9;i<15;i++)put(14-i,8,i);
        for(int i=0;i<8;i++)put(size-1-i,8,i);
        for(int i=8;i<15;i++)put(8,size-15+i,i);
        dark[size-8,8]=true;fixedCell[size-8,8]=true;
    }
    static long Penalty(bool[,] dark,int size){
        long score=0;int darkCount=0;
        for(int pass=0;pass<2;pass++)for(int a=0;a<size;a++){
            int run=1;
            for(int b=1;b<size;b++){
                bool now=pass==0?dark[a,b]:dark[b,a],before=pass==0?dark[a,b-1]:dark[b-1,a];
                if(now==before){run++;if(run==5)score+=3;else if(run>5)score++;}else run=1;
            }
            for(int b=0;b+10<size;b++){
                bool match1=true,match2=true;
                for(int k=0;k<11;k++){bool cell=pass==0?dark[a,b+k]:dark[b+k,a];bool p=k==0||k==2||k==3||k==4||k==6;
                    if(cell!=p)match1=false;bool q=k==4||k==6||k==7||k==8||k==10;if(cell!=q)match2=false;}
                if(match1)score+=40;if(match2)score+=40;
            }
        }
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            if(dark[y,x])darkCount++;
            if(x+1<size&&y+1<size&&dark[y,x]==dark[y,x+1]&&dark[y,x]==dark[y+1,x]&&dark[y,x]==dark[y+1,x+1])score+=3;
        }
        int total=size*size;score+=10*(int)((Math.Abs(darkCount*20L-total*10L)+total-1)/total-1);
        return score;
    }
}
