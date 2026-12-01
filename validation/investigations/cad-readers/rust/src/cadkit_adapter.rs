use cadkit_core::{Document,Entity,EntityKind,Point3,Vec3,ReadOptions,
    geom_ops::{EllipseArc,Transform,arbitrary_axes,bulge_to_arc,ellipse_arc,nurbs_eval,interpolate_fit_points}};
use serde_json::{json,Value};
use spandraft_cad_spike::{curve,run,Point,PARAM};
use std::{path::Path,time::Instant,f64::consts::TAU};

fn pt(p:Point3)->Point {[p.x,p.y,p.z]}
fn v(v:Vec3)->Point {[v.x,v.y,v.z]}
fn conic(kind:&str,a:EllipseArc,closed:bool)->Value {
    curve(kind,PARAM.iter().map(|t|pt(a.point(a.t0+a.sweep()* *t))).collect(),Some((pt(a.center),v(a.u),v(a.v))),closed)
}
fn circle(center:Point3,r:f64,normal:Vec3,start:f64,end:f64)->EllipseArc {
    let (u,w,_)=arbitrary_axes(normal);
    ellipse_arc(center,u.scaled(r),1.,u.cross(w),start,end)
}
fn spline_points(degree:usize,knots:&[f64],control:&[Point3],weights:&[f64],samples:usize)->Option<Vec<Point>> {
    let lo=*knots.get(degree)?;
    let hi=*knots.get(control.len())?;
    (0..samples).map(|i|nurbs_eval(degree,knots,control,weights,lo+(hi-lo)*i as f64/(samples-1) as f64).map(pt)).collect()
}
fn shapes(e:&Entity)->Vec<Value> {
    use EntityKind::*;
    match &e.kind {
        Line{start,end}=>vec![curve("LINE",PARAM.iter().map(|t|pt(start.lerp(*end,*t))).collect(),None,false)],
        Circle{center,radius,normal}=>vec![conic("CIRCLE",circle(*center,*radius,*normal,0.,TAU),true)],
        Arc{center,radius,normal,start_angle,end_angle}=>vec![conic("ARC",circle(*center,*radius,*normal,*start_angle,*end_angle),false)],
        Ellipse{center,major_axis,ratio,normal,start_param,end_param}=>vec![conic("ELLIPSE",
            ellipse_arc(*center,*major_axis,*ratio,*normal,*start_param,*end_param),(*end_param-*start_param).abs()>=TAU-1e-12)],
        Spline{fit_points,control_points,..} if control_points.is_empty()&&!fit_points.is_empty()=>
            vec![curve("SPLINE_FIT_POINTS",fit_points.iter().copied().map(pt).collect(),None,false)],
        Spline{degree,knots,control_points,weights,..}=>spline_points(*degree as usize,knots,control_points,weights,5)
            .map(|s|vec![curve("SPLINE",s,None,false)]).unwrap_or_default(),
        Polyline{vertices,closed,normal}=>{
            let (x,y,z)=arbitrary_axes(*normal);
            let pairs=vertices.iter().zip(vertices.iter().cycle().skip(1)).take(vertices.len().saturating_sub(usize::from(!closed)));
            pairs.map(|(a,b)|{
                if a.bulge==0. {return curve("LINE",PARAM.iter().map(|t|pt(a.position.lerp(b.position,*t))).collect(),None,false);}
                let av=Point3::ORIGIN.vector_to(a.position);
                let bv=Point3::ORIGIN.vector_to(b.position);
                if let Some(bulge)=bulge_to_arc((av.dot(x),av.dot(y)),(bv.dot(x),bv.dot(y)),a.bulge) {
                    let frame=Transform::from_axes(x,y,z,Vec3::new(0.,0.,0.));
                    let mut a=EllipseArc::circle(Point3::new(bulge.center.0,bulge.center.1,av.dot(z)),bulge.radius,bulge.start_angle,bulge.end_angle());
                    a.t1=bulge.end_angle();
                    conic("ARC",a.transformed(&frame),false)
                } else {json!({"kind":"UNSUPPORTED"})}
            }).collect()
        }
        _=>Vec::new(),
    }
}
fn native_dwg(bytes:&[u8])->Value {
    use cadkit_dwg::native::ObjectData;
    match cadkit_dwg::native::read_native(bytes,&ReadOptions::default()) {
        Ok(dwg)=>{
            let fields:Vec<_>=dwg.objects.iter().filter_map(|(h,o)|{
                let value=match &o.data {
                    ObjectData::Spline(s)=>json!({"fit":s.fit_points,"control":s.control_points,"knots":s.knots,
                        "weights":s.weights,"degree":s.degree,"startTangent":s.start_tangent,"endTangent":s.end_tangent}),
                    ObjectData::Polyline(l)=>json!({"flags":l.flags,"native":format!("{l:?}")}),
                    ObjectData::Dimension(d)=>json!({"native":format!("{d:?}")}),
                    ObjectData::Line(l)=>json!({"normal":l.extrusion,"thickness":l.thickness}),
                    ObjectData::Circle(c)=>json!({"normal":c.extrusion,"thickness":c.thickness,"center":c.center}),
                    ObjectData::Arc(a)=>json!({"normal":a.extrusion,"thickness":a.thickness,"center":a.center}),
                    ObjectData::AttDef(a)=>json!({"type":"ATTDEF","native":format!("{a:?}")}),
                    ObjectData::BlockHeader(b)=>json!({"base":b.base_point,"name":b.entry.name}),
                    _=>return None,
                };
                Some(json!({"handle":format!("{h:X}"),"fields":value}))
            }).collect();
            json!({"sections":dwg.section_names,"notes":dwg.warnings,"entities":fields})
        }
        Err(e)=>json!({"error":format!("{e:?}")})
    }
}
fn native_dxf(bytes:&[u8])->Value {
    use cadkit_dxf::native::Tokenizer;
    use std::collections::BTreeMap;
    let mut records=BTreeMap::new();
    let mut fields=BTreeMap::new();
    let mut handle=None;
    let mut kind=String::new();
    for pair in Tokenizer::new(bytes) {
        let pair=match pair {Ok(pair)=>pair,Err(e)=>return json!({"records":records,"error":format!("{e:?}")})};
        match pair.code {
            0=>{
                if let Some(h)=handle.take() {
                    if !fields.is_empty() {records.insert(h,std::mem::take(&mut fields));}
                }
                fields.clear();
                kind=pair.value.as_str().unwrap_or("").to_string();
            }
            5=>handle=pair.value.as_str().map(|h|h.trim().to_ascii_uppercase()),
            12|22|32|13|23|33 if kind=="SPLINE" =>{
                fields.insert(pair.code,pair.value.as_f64());
            }
            39|210|220|230 if matches!(kind.as_str(),"LINE"|"CIRCLE"|"ARC")=>{
                fields.insert(pair.code,pair.value.as_f64());
            }
            _=>{}
        }
    }
    json!({"records":records})
}
fn scan(path:&Path,fixture:bool,start:Instant)->Result<Value,String> {
    let bytes=std::fs::read(path).map_err(|e|e.to_string())?;
    let doc=cadkit::read(&bytes).map_err(|e|format!("{e:?}"))?;
    let millis=start.elapsed().as_secs_f64()*1000.;
    let is_dwg=path.extension().is_some_and(|x|x.eq_ignore_ascii_case("dwg"));
    let mut probes=Vec::new();
    let mut fits=Vec::new();
    let model_entities=doc.model_space().map(|m|m.entities.as_slice()).unwrap_or_default();
    for e in doc.models.iter().flat_map(|m|m.entities.iter()).chain(doc.blocks.iter().flat_map(|b|b.entities.iter())) {
        if let EntityKind::Spline{fit_points,control_points,closed,..}=&e.kind {
            if !fit_points.is_empty() && control_points.is_empty() {
                let fit=interpolate_fit_points(fit_points,*closed);
                let result=fit.as_ref().and_then(|(d,k,c)|spline_points(*d as usize,k,c,&[],1025));
                fits.push(json!({"handle":e.id.map(|h|format!("{h:X}")),"layer":e.layer,
                    "samples":result,"representation":fit.map(|(d,k,c)|json!({"degree":d,"knots":k,"control":c}))}));
            }
        }
    }
    if fixture {
        for e in model_entities {
            let name=e.layer.as_deref().unwrap_or("");
            if let EntityKind::Insert{block,position,scale,rotation,normal,..}=&e.kind {
                let mut copy:Document=doc.clone();
                copy.model_space_mut().entities=vec![e.clone()];
                let stats=copy.explode_inserts(16);
                let out:Vec<_>=copy.model_space().into_iter().flat_map(|m|m.entities.iter()).flat_map(shapes).collect();
                probes.push(json!({"name":name,"method":"Explode","shapes":out,"truncated":stats.truncated}));
                if let Some(block)=doc.block(block) {
                    let t=Transform::from_insert(*position,*scale,*rotation,*normal,block.base_point);
                    let out:Vec<_>=block.entities.iter().flat_map(|e|shapes(&e.transformed(&t))).collect();
                    probes.push(json!({"name":name,"method":"ApplyTransform","shapes":out}));
                    if name.contains("T_M90")||name.contains("T_M270") {
                        let mut t=t;
                        t.x.x=0.;t.y.y=0.;
                        let out:Vec<_>=block.entities.iter().filter(|e|matches!(e.kind,EntityKind::Arc{..}))
                            .flat_map(|e|shapes(&e.transformed(&t))).collect();
                        probes.push(json!({"name":name,"method":"Exact zero diagonal","shapes":out}));
                    }
                }
            } else {
                let out=shapes(e);
                if !out.is_empty() { probes.push(json!({"name":name,"method":"Direct","shapes":out,"handle":e.id.map(|h|format!("{h:X}"))})); }
            }
        }
    }
    // Measure the native document on the real files as well. Insert/Dimension graphics
    // are kept apart because their represented layers and references are separate.
    let sampled:Vec<_>=model_entities.iter().map(|e|{
        let out=if matches!(e.kind,EntityKind::Insert{..}) && !fixture {
            let mut copy=doc.clone();
            copy.model_space_mut().entities=vec![e.clone()];
            copy.explode_inserts(16);
            copy.model_space().into_iter().flat_map(|m|m.entities.iter()).flat_map(shapes).collect()
        } else { shapes(e) };
        json!({"handle":e.id.map(|h|format!("{h:X}")),"shapes":out})
    }).collect();
    let version=doc.source.version.clone();
    let units=doc.units.to_insunits();
    let native=if is_dwg {native_dwg(&bytes)} else {Value::Null};
    let raw_dxf=if is_dwg {Value::Null} else {native_dxf(&bytes)};
    Ok(json!({"ok":true,"version":version,"units":units,"elapsedMs":millis,
        "document":doc,"nativeDwg":native,"nativeDxf":raw_dxf,"roots":sampled,"probes":probes,"fitTrials":fits,
        "thumbnailApi":false}))
}
fn main(){run(scan)}
