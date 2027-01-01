// Pixel-space calculations for the untrimmed 522 x 579 R2 frames. Origin at upper left.
float BookBump(float x,float radius) {
    float u = saturate(1.0-abs(x)/radius);
    return u*u*(3.0-2.0*u);
}
float BookRect(float2 p,float2 halfSize,float radius) {
    float2 q=abs(p)-halfSize+float2(radius,radius);
    return length(max(q,float2(0.0,0.0)))+min(max(q.x,q.y),0.0)-radius;
}
float BookFlash(float2 q,float radius) {
    float2 a=abs(q)/radius;
    float d=min(a.x,a.y)+0.073*max(a.x,a.y);
    return BookBump(d,0.116)*BookBump(max(a.x,a.y),1.0)+0.62*BookBump(length(a),0.48);
}
float3 BookPrism(float phi) {
    float3 k=abs(frac(float3(0.0,0.666667,0.333333)+float3(phi,phi,phi))*6.0-3.0);
    return float3(0.25,0.26,0.33)+saturate(k-1.0)*float3(0.75,0.74,0.67);
}
// Input and output are display RGB. Never change source alpha.
float3 BookFoil(float3 baseRGB,float2 uv,float grade,float phase,float amount) {
    float2 p=uv*float2(522.0,579.0);
    float2 q=p-float2(266.5,279.0);
    float r=BookRect(q,float2(247.5,261.0),87.0);
    float shield=BookRect(p-float2(264.0,529.5),float2(204.0,49.5),49.5);
    float paper=smoothstep(0.32,0.55,max(max(baseRGB.r,baseRGB.g),baseRGB.b));
    float safe=paper*smoothstep(0.0,2.0,shield);
    float rim=BookBump(r+36.0,24.0);
    float star=0.0;
    if (grade>3.5) star=1.0-smoothstep(44.0,55.0,length(p-float2(61.0,61.0)));
    float mask=safe*max(rim,star);
    if(mask<0.001) return baseRGB;
    float t=frac(phase);
    float diag=uv.x+0.37*uv.y;
    float3 col=baseRGB;
    float3 ivory=float3(1.0,0.988,0.893);
    float fire=0.0;
    if (grade<1.5) {
        // Biscuit: soft short top-edge reflection with a long rest.
        float head=frac(t+0.06)*2.8-0.26;
        float shine=BookBump(diag-head,0.245)*BookBump(uv.y-0.08,0.35);
        col=lerp(col,ivory,0.83*shine);
    } else if (grade<2.5) {
        // Lime: two linked strips of light.
        float x=diag-(frac(t+0.09)*2.55-0.30);
        fire=0.83*BookBump(x,0.155)+0.73*BookBump(x+0.187,0.043);
        col=lerp(col,float3(0.945,1.0,0.71),saturate(fire));
        col+=0.54*BookFlash(p-float2(481.0,404.0),42.0)*BookBump(x,0.2);
    } else if (grade<3.5) {
        // Soda: a wave moving up through the blue with rising glass beads.
        float h=frac(t+0.075)*1.85-0.28;
        float w=1.0-uv.y+0.046*sin(uv.x*11.0+t*6.283185)-h;
        col=lerp(col,float3(0.40,1.0,1.0),BookBump(w,0.35)*0.89);
        col+=float3(0.8,0.89,1.0)*BookBump(w,0.068);
        float2 a=p-float2(54.0,562.0-frac(t*2.0+0.2)*622.0);
        float2 b=p-float2(478.0,573.0-frac(t*2.0+0.68)*622.0);
        float bubbles=BookBump(length(a)-8.0,3.4)+BookBump(length(b)-10.0,3.6);
        col+=float3(0.95,1.0,1.0)*(0.85*bubbles+1.5*star*BookFlash(p-float2(61.0,61.0),52.0)*BookBump(w,0.31));
    } else if (grade<4.5) {
        // Honey: warm foil, travelling light and a spangled tail.
        float x=diag-(frac(t+0.12)*2.16-0.35);
        float2 o=q/float2(214.0,225.0);
        float a=t*6.283185-2.31;
        float2 v=float2(cos(a),sin(a));
        float2 tip=v/max(abs(v.x),abs(v.y));
        float d=length(o-tip);
        float hot=BookBump(d,0.75)+0.88*BookBump(x,0.105)+0.44*BookBump(x+0.155,0.045);
        col=lerp(col,float3(1.0,0.74,0.04),0.23);
        col=lerp(col,ivory,saturate(hot));
        col+=float3(1.0,0.93,0.45)*(BookFlash((o-tip)*210.0,58.0)+BookBump(x,0.052)*0.45);
        col+=1.45*(BookFlash(p-float2(63.0,60.0),53.0)*BookBump(x,0.26)+BookFlash(p-float2(460.0,68.0),42.0)*BookBump(x,0.22));
    } else {
        // Holographic: foil changes direction with the virtual tilt. Gold star stays gold.
        float ang=6.283185*t;
        float2 tilt=float2(0.82*cos(ang),sin(ang));
        float m=dot(uv-float2(0.5,0.5),tilt);
        float hue=1.48*m+0.32*uv.y+t+0.085*sin(19.0*m+ang);
        float3 holo=BookPrism(hue);
        float strip=m+0.30*sin(ang*2.0);
        float s=0.70*BookBump(strip,0.095)+0.56*BookBump(strip+0.135,0.022);
        float soft=0.55*BookBump(diag-1.61*frac(t*2.0)+0.11,0.10);
        col=lerp(col,holo,0.93*(1.0-star));
        col=lerp(col,float3(1.0,1.0,1.0),saturate(s+soft));
        float f1=BookFlash(p-float2(57.0,60.0),61.0)*BookBump(t-0.18,0.13);
        float f2=BookFlash(p-float2(481.0,138.0),51.0)*BookBump(t-0.46,0.11);
        float f3=BookFlash(p-float2(54.0,287.0),51.0)*BookBump(t-0.77,0.12);
        col+=float3(1.0,0.96,0.94)*(f1+f2+f3)*1.4;
    }
    return lerp(baseRGB,saturate(col),saturate(amount)*mask);
}
