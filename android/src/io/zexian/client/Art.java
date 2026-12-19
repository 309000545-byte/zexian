package io.zexian.client;

import android.content.Context;
import android.view.*;
import android.graphics.*;
import android.graphics.drawable.*;
import android.util.*;
import android.widget.*;
import android.text.TextUtils;

final class Art {
    static final int INK=0xff132746,SECOND=0xff526783,SUB=0xff657a98,BLUE=0xff215de8,PALE=0xffeaf1ff,
        BORDER=0xffdce5f1,WHITE=0xffffffff,CANVAS=0xfff3f6fb,GREEN=0xff008568,RED=0xffb74038,NAVY=0xff193967;
    static final int F=-1,W=-2;
    final Context ctx;
    final float density;
    Art(Context context){ctx=context;density=ctx.getResources().getDisplayMetrics().density;}
    int d(float dp){return Math.round(dp*density);}
    LinearLayout stack(){
        LinearLayout v=new LinearLayout(ctx);v.setOrientation(LinearLayout.VERTICAL);return v;
    }
    LinearLayout row(){
        LinearLayout v=stack();v.setOrientation(LinearLayout.HORIZONTAL);v.setGravity(Gravity.CENTER_VERTICAL);return v;
    }
    LinearLayout.LayoutParams lp(int w,int h){
        return new LinearLayout.LayoutParams(w>0?d(w):w,h>0?d(h):h);
    }
    LinearLayout.LayoutParams weight(int h){LinearLayout.LayoutParams l=lp(0,h);l.weight=1;return l;}
    <T extends View> T add(LinearLayout to,T v,int w,int h){to.addView(v,lp(w,h));return v;}
    void spacer(LinearLayout to,int height){add(to,new Space(ctx),1,height);}
    void gap(LinearLayout to,int width){add(to,new Space(ctx),width,1);}
    void pad(View v,int x,int y){v.setPadding(d(x),d(y),d(x),d(y));}
    TextView text(String label,int size,int color,boolean bold){
        TextView t=new TextView(ctx);
        t.setText(label);t.setTextSize(TypedValue.COMPLEX_UNIT_SP,size);t.setTextColor(color);
        t.setGravity(Gravity.CENTER_VERTICAL|Gravity.START);
        if(bold)t.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
        t.setIncludeFontPadding(false);
        t.setLineSpacing(d(2),1);
        return t;
    }
    TextView single(TextView v){
        v.setSingleLine(true);v.setEllipsize(TextUtils.TruncateAt.END);return v;
    }
    TextView hint(String label){return text(label,13,SECOND,false);}
    GradientDrawable round(int fill,int stroke,int radius){
        GradientDrawable shape=new GradientDrawable();
        shape.setColor(fill);shape.setCornerRadius(d(radius));
        if(stroke!=0)shape.setStroke(Math.max(1,d(0.8f)),stroke);return shape;
    }
    void surface(View v,int fill,int stroke,int radius){
        v.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x1e4778cb),
            round(fill,stroke,radius),round(WHITE,0,radius)));
    }
    LinearLayout card(LinearLayout parent){
        LinearLayout c=stack();c.setBackground(round(WHITE,0,18));pad(c,16,16);c.setElevation(d(1));
        add(parent,c,F,W);return c;
    }
    TextView button(String s,int fg,int bg,int border,int size){
        TextView v=single(text(s,size,fg,true));v.setGravity(Gravity.CENTER);
        v.setClickable(true);v.setFocusable(true);v.setMinHeight(d(44));pad(v,9,4);surface(v,bg,border,12);
        v.setAccessibilityDelegate(new View.AccessibilityDelegate(){
            @Override public void onInitializeAccessibilityNodeInfo(View host,android.view.accessibility.AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host,info);info.setClassName("android.widget.Button");
            }
        });
        return v;
    }
    TextView minor(String s){return button(s,BLUE,0x00000000,0,13);}
    void enabled(View v,boolean yes){v.setEnabled(yes);v.setAlpha(yes?1f:0.46f);}
    void line(LinearLayout parent){
        View v=new View(ctx);v.setBackgroundColor(0xffe9eef6);parent.addView(v,new LinearLayout.LayoutParams(F,1));
    }
    static final class Atlas extends View {
        final Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
        Atlas(Context c){super(c);setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);}
        @Override protected void onDraw(Canvas c){
            int w=getWidth(),h=getHeight();float d=getResources().getDisplayMetrics().density;
            c.save();c.translate(w,h*.5f);c.scale(d,d);
            pen.setStyle(Paint.Style.STROKE);pen.setStrokeWidth(0.8f);pen.setColor(0x285db7ff);
            float r=Math.max(108,h/d*.78f);
            for(float f:new float[]{1,.76f,.42f}){
                c.drawOval(new RectF(-45-r*f,-r+10,-45+r*f,r+10),pen);
            }
            c.drawLine(-45,-r,-45,r,pen);
            c.drawOval(new RectF(-45-r,-26,-45+r,44),pen);
            c.drawLine(-45-r,9,-45+r,9,pen);
            Path p=new Path();
            p.moveTo(-193,82);p.cubicTo(-152,4,-125,24,-87,-5);p.cubicTo(-50,-34,-29,17,14,-59);
            pen.setColor(0x9d87ddff);pen.setPathEffect(new DashPathEffect(new float[]{4,4},0));pen.setStrokeWidth(1.35f);
            c.drawPath(p,pen);pen.setPathEffect(null);pen.setStyle(Paint.Style.FILL);
            for(float[] dot:new float[][]{{-87,-5},{-135,18},{-33,-14}}){
                pen.setColor(0x2869edec);c.drawCircle(dot[0],dot[1],8,pen);
                pen.setColor(0xff7eeae2);c.drawCircle(dot[0],dot[1],3,pen);
            }
            c.restore();
        }
    }
}
