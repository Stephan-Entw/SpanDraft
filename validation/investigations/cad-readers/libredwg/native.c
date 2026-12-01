#include <math.h>
#include <stdio.h>
#include <string.h>
#include "dwg.h"
#include "dwg_api.h"

/* Numeric helpers exported by 0.15. Their declarations are in src/geom.h. */
int spline_eval(BITCODE_3DPOINT *, const Dwg_Entity_SPLINE *, double);
int spline_from_fit_points(const Dwg_Entity_SPLINE *, Dwg_Entity_SPLINE *);
int bulge_split(BITCODE_2BD *, int, BITCODE_2BD, BITCODE_2BD, double);

static void point(BITCODE_3DPOINT p) {
    printf("[%.17g,%.17g,%.17g]",p.x,p.y,p.z);
}

static void spline(const Dwg_Entity_SPLINE *source) {
    Dwg_Entity_SPLINE fit;
    const Dwg_Entity_SPLINE *s = source;
    printf(",\"weights\":[");
    for (unsigned i=0;i<source->num_ctrl_pts;i++) printf("%s%.17g",i?",":"",source->ctrl_pts[i].w);
    printf("],\"knots\":[");
    for (unsigned i=0;i<source->num_knots;i++) printf("%s%.17g",i?",":"",source->knots[i]);
    printf("],\"fit\":[");
    for (unsigned i=0;i<source->num_fit_pts;i++) {
        if (i) putchar(',');
        point(source->fit_pts[i]);
    }
    printf("],\"startTangent\":");
    point(source->beg_tan_vec);
    printf(",\"endTangent\":");
    point(source->end_tan_vec);
    if (!source->num_ctrl_pts) {
        if (!spline_from_fit_points(source,&fit)) {
            printf(",\"samples\":[],\"reconstructed\":false");
            return;
        }
        s = &fit;
    }
    printf(",\"reconstructed\":%s,\"control\":[",s==source?"false":"true");
    for (unsigned i=0;i<s->num_ctrl_pts;i++) {
        if (i) putchar(',');
        point((BITCODE_3DPOINT){s->ctrl_pts[i].x,s->ctrl_pts[i].y,s->ctrl_pts[i].z});
    }
    printf("],\"samples\":[");
    if (s->knots && s->num_knots > s->num_ctrl_pts && s->degree < s->num_ctrl_pts) {
        double lo = s->knots[s->degree], hi = s->knots[s->num_ctrl_pts];
        for (int i=0; i<=1024; i++) {
            if (i) putchar(',');
            BITCODE_3DPOINT p;
            if (spline_eval(&p,s,lo+(hi-lo)*i/1024.)) point(p);
            else printf("null");
        }
    }
    putchar(']');
}

static void polyline(const Dwg_Object *o, int legacy) {
    const Dwg_Entity_POLYLINE_2D *p=o->tio.entity->tio.POLYLINE_2D;
    int ec=0, ep=0, eb=0;
    BITCODE_BL count=dwg_object_polyline_2d_get_numpoints(o,&ec);
    dwg_point_2d *points=dwg_object_polyline_2d_get_points(o,&ep);
    double *bulges=dwg_object_polyline_2d_get_bulges(o,&eb);
    printf(",\"flags\":%u,\"elevation\":%.17g,\"normal\":",p->flag,p->elevation);
    point(p->extrusion);
    printf(",\"getterErrors\":[%d,%d,%d],\"vertices\":[",ec,ep,eb);
    for (unsigned i=0;points && bulges && i<count;i++) {
        if (i) putchar(',');
        printf("[%.17g,%.17g,%.17g]",points[i].x,points[i].y,bulges[i]);
    }
    putchar(']');
    if (!legacy || !points || !bulges || count<2) return;
    printf(",\"segments\":[");
    unsigned n=(p->flag&1)?count:count-1;
    for (unsigned i=0;i<n;i++) {
        BITCODE_2BD a={points[i].x,points[i].y}, b={points[(i+1)%count].x,points[(i+1)%count].y};
        BITCODE_2BD xy[4];
        int size=bulge_split(xy,4,a,b,bulges[i]);
        if (i) putchar(',');
        if (size!=4 && !(size==1 && bulges[i]==0.)) {
            printf("null");
            continue;
        }
        putchar('[');
        for (int j=0;j<5;j++) {
            double t=j/4.;
            BITCODE_2BD q=j==4 ? b : size==4 ? xy[j] : (BITCODE_2BD){a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t};
            dwg_point_3d v={q.x,q.y,p->elevation}, w, ext={p->extrusion.x,p->extrusion.y,p->extrusion.z};
            dwg_geom_transform_OCS(&w,v,ext);
            if (j) putchar(',');
            point((BITCODE_3DPOINT){w.x,w.y,w.z});
        }
        putchar(']');
    }
    putchar(']');
}

static void conic(BITCODE_3DPOINT center, double radius, double start, double end,
                  BITCODE_3DPOINT normal) {
    printf(",\"samples\":[");
    for (int i=0;i<5;i++) {
        double a=start+(end-start)*i/4.;
        dwg_point_3d p={center.x+radius*cos(a),center.y+radius*sin(a),center.z}, out;
        dwg_point_3d ext={normal.x,normal.y,normal.z};
        dwg_geom_transform_OCS(&out,p,ext);
        if (i) putchar(',');
        point((BITCODE_3DPOINT){out.x,out.y,out.z});
    }
    putchar(']');
}

int main(int argc, char **argv) {
    if (argc<3) return 2;
    Dwg_Data doc={0};
    int err = !strcmp(argv[1],"dxf") ? dxf_read_file(argv[2],&doc) : dwg_read_file(argv[2],&doc);
    int json_error=-1;
    if (argc==4 && err<DWG_ERR_CRITICAL) json_error=dwg_write_json(argv[3],&doc);
    const char *version="";
    const char *versions[]={"AC1009","AC1014","AC1015","AC1032"};
    for (unsigned i=0;i<sizeof(versions)/sizeof(*versions);i++)
        if (doc.header.version==dwg_version_hdr_type(versions[i])) version=versions[i];
    printf("{\"readerCode\":%d,\"writeCode\":%d,\"version\":\"%s\",\"units\":%u,\"entities\":[",
           err,json_error,version,doc.header_vars.INSUNITS);
    int found=0;
    if (err<DWG_ERR_CRITICAL) for (unsigned i=0;i<doc.num_objects;i++) {
        const Dwg_Object *o=&doc.object[i];
        int kind=o->fixedtype;
        if (kind!=DWG_TYPE_SPLINE && kind!=DWG_TYPE_ARC && kind!=DWG_TYPE_LINE &&
            kind!=DWG_TYPE_CIRCLE && kind!=DWG_TYPE_POLYLINE_2D) continue;
        if (found++) putchar(',');
        printf("{\"handle\":\"%llX\",\"index\":%u,\"kind\":\"%s\"",
               (unsigned long long)o->handle.value,i,o->name);
        int layer_error=0;
        const char *layer=dwg_ent_get_layer_name(o->tio.entity,&layer_error);
        printf(",\"layer\":\"");
        for (const unsigned char *p=(const unsigned char *)layer; !layer_error && p && *p; ++p) {
            if (*p=='"' || *p=='\\') putchar('\\');
            if (*p<32) printf("\\u%04x",*p);
            else putchar(*p);
        }
        putchar('"');
        if (kind==DWG_TYPE_SPLINE) spline(o->tio.entity->tio.SPLINE);
        else if (kind==DWG_TYPE_POLYLINE_2D) polyline(o,!strcmp(version,"AC1009"));
        else if (kind==DWG_TYPE_LINE) {
            const Dwg_Entity_LINE *l=o->tio.entity->tio.LINE;
            printf(",\"start\":");
            point(l->start);
            printf(",\"end\":");
            point(l->end);
        }
        else if (kind==DWG_TYPE_ARC) {
            const Dwg_Entity_ARC *a=o->tio.entity->tio.ARC;
            double end=a->end_angle;
            printf(",\"radius\":%.17g",a->radius);
            if (end<a->start_angle) end+=6.2831853071795864769;
            conic(a->center,a->radius,a->start_angle,end,a->extrusion);
        } else {
            const Dwg_Entity_CIRCLE *c=o->tio.entity->tio.CIRCLE;
            printf(",\"radius\":%.17g",c->radius);
            conic(c->center,c->radius,0.,6.2831853071795864769,c->extrusion);
        }
        putchar('}');
    }
    puts("]}");
    dwg_free(&doc);
    return 0;
}
