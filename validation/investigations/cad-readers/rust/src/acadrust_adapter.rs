use acadrust::{CadDocument,DxfReader,DwgReader,entities::{Dimension as Dim,EntityType},
    types::{Vector3,Transform,Matrix3}};
use serde_json::{json,Value};
use spandraft_cad_spike::{p,curve,run,Point,PARAM};
use std::{f64::consts::TAU,path::Path,time::Instant,collections::HashMap};

fn pt(v:Vector3)->Point { [v.x,v.y,v.z] }
fn xyz(v:Vector3)->Value { p(pt(v)) }
fn geometry(e:&EntityType)->Option<Value> {
    use EntityType::*;
    match e {
        Line(l)=>Some(curve("LINE",PARAM.iter().map(|t|pt(l.start+(l.end-l.start)* *t)).collect(),None,false)),
        Arc(a)=>{
            let frame=Matrix3::arbitrary_axis(a.normal);
            Some(curve("ARC",PARAM.iter().map(|t|pt(a.point_at_angle_wcs(a.start_angle+a.sweep_angle()* *t))).collect(),
                Some((pt(a.center_wcs()),pt(frame.transform_point(Vector3::new(a.radius,0.,0.))),pt(frame.transform_point(Vector3::new(0.,a.radius,0.))))),false))
        }
        Circle(c)=>{
            let frame=Matrix3::arbitrary_axis(c.normal);
            Some(curve("CIRCLE",PARAM.iter().map(|t|pt(c.point_at_angle_wcs(TAU* *t))).collect(),
                Some((pt(c.center_wcs()),pt(frame.transform_point(Vector3::new(c.radius,0.,0.))),pt(frame.transform_point(Vector3::new(0.,c.radius,0.))))),true))
        }
        Ellipse(el)=>{
            // Read the native ellipse's parameterization, without applying any transform here.
            let u=el.major_axis;
            let v=el.normal.normalize().cross(&u)*el.minor_axis_ratio;
            let mut sweep=(el.end_parameter-el.start_parameter).rem_euclid(TAU);
            if sweep==0. { sweep=TAU; }
            Some(curve("ELLIPSE",PARAM.iter().map(|t|{let a=el.start_parameter+sweep* *t;
                pt(el.center+u*a.cos()+v*a.sin())}).collect(),Some((pt(el.center),pt(u),pt(v))),el.is_full()))
        }
        _=>None,
    }
}

fn raw(e:&EntityType, scope:&str)->Value {
    use EntityType::*;
    let mut kind=e.as_entity().entity_type();
    let fields=match e {
        Line(l)=>json!({"start":xyz(l.start),"end":xyz(l.end),"normal":xyz(l.normal),"thickness":l.thickness}),
        Arc(a)=>json!({"center":xyz(a.center),"normal":xyz(a.normal),"radius":a.radius,"thickness":a.thickness,
            "startAngle":a.start_angle,"endAngle":a.end_angle}),
        Circle(c)=>json!({"center":xyz(c.center),"normal":xyz(c.normal),"radius":c.radius,"thickness":c.thickness}),
        Ellipse(a)=>json!({"center":xyz(a.center),"normal":xyz(a.normal),"major":xyz(a.major_axis),"ratio":a.minor_axis_ratio,
            "startParameter":a.start_parameter,"endParameter":a.end_parameter}),
        Insert(i)=>json!({"block":i.block_name,"point":xyz(i.insert_point),"angle":i.rotation,"scale":p([i.x_scale(),i.y_scale(),i.z_scale()]),
            "normal":xyz(i.normal),"rows":i.row_count,"columns":i.column_count,
            "attributes":i.attributes.iter().map(|a|format!("{:X}",a.common.handle.value())).collect::<Vec<_>>()}),
        Spline(s)=>json!({"degree":s.degree,"flags":s.dxf_flags,"control":s.control_points.iter().copied().map(xyz).collect::<Vec<_>>(),
            "fit":s.fit_points.iter().copied().map(xyz).collect::<Vec<_>>(),"knots":s.knots,"weights":s.weights,
            "startTangent":xyz(s.begin_tangent),"endTangent":xyz(s.end_tangent)}),
        Polyline2D(l)=>{kind="POLYLINE";json!({"normal":xyz(l.normal),"flags":l.flags.bits(),"elevation":l.elevation,
            "points":l.vertices.iter().map(|v|xyz(v.location)).collect::<Vec<_>>(),"bulges":l.vertices.iter().map(|v|v.bulge).collect::<Vec<_>>()})},
        Polyline3D(l)=>{kind="POLYLINE";json!({"flags":l.flags.to_bits(),"points":l.vertices.iter().map(|v|xyz(v.position)).collect::<Vec<_>>()})},
        LwPolyline(l)=>json!({"normal":xyz(l.normal),"flags":(l.is_closed as i32)+128*(l.plinegen as i32),"elevation":l.elevation,
            "points":l.vertices.iter().map(|v|p([v.location.x,v.location.y,0.])).collect::<Vec<_>>(),
            "bulges":l.vertices.iter().map(|v|v.bulge).collect::<Vec<_>>() }),
        Dimension(d)=>{
            kind="DIMENSION";
            let measurement=match d.as_ref() { Dim::Angular2Ln(a)=>a.measurement_radians(),Dim::Angular3Pt(a)=>a.measurement_radians(),_=>d.measurement() };
            let b=d.base();
            json!({"measurement":measurement,"storedMeasurement":b.actual_measurement,"definitionPoint":xyz(d.definition_point()),
                "pictureBlock":b.block_name,"normal":xyz(b.normal),"text":b.text})
        }
        Extended(x)=>{
            kind=x.class_name();
            json!({"payload":x.data})
        }
        Unknown(x)=>{
            kind=&x.dxf_name;
            json!({})
        }
        _=>json!({}),
    };
    json!({"handle":format!("{:X}",e.common().handle.value()),"scope":scope,"kind":kind,"layer":e.common().layer,"fields":fields})
}

fn expand(doc:&mut CadDocument,e:&EntityType,depth:usize,out:&mut Vec<Value>, trace:&mut Vec<Value>) {
    if depth>16 { return; }
    if let Some(s)=geometry(e) { out.push(s); }
    else if let EntityType::Spline(s)=e {
        if s.control_points.is_empty()&&!s.fit_points.is_empty() {
            out.push(curve("SPLINE_FIT_POINTS",s.fit_points.iter().copied().map(pt).collect(),None,false));
        }
    }
    else if matches!(e,EntityType::Insert(_)|EntityType::LwPolyline(_)|EntityType::Polyline2D(_)|EntityType::Polyline3D(_)) {
        let parts=doc.explode_entity(e);
        if let EntityType::Insert(i)=e {
            let record=doc.block_records.get(&i.block_name);
            trace.push(json!({"depth":depth,"block":i.block_name,"parts":parts.len(),"multiple":i.is_minsert(),
                "definition":record.map(|b|json!({"explodable":b.explodable,"external":b.flags.is_external,
                "xref":b.flags.is_xref,"xrefOverlay":b.flags.is_xref_overlay,"xrefPath":b.xref_path,
                "listed":b.entity_handles.len(),"resolved":b.entity_handles.iter().filter(|h|doc.get_entity(**h).is_some()).count()}))}));
        }
        for element in parts { expand(doc,&element,depth+1,out,trace); }
    }
}
#[cfg(feature="render-spike")]
fn render_splines(doc:&CadDocument)->(Vec<Value>,Vec<Value>) {
    use acadrust::render::{self,Curve};
    fn at(curve:&Curve,t:f64)->Vector3 {
        match curve {
            Curve::Line{start,end}=>*start+(*end-*start)*t,
            Curve::Elliptic{center,u,v,start,sweep}=>{let a=start+sweep*t;*center+*u*a.cos()+*v*a.sin()}
            Curve::Cubic{p0,p1,p2,p3,weights}=>{
                let z=1.-t;
                let b=[z*z*z,3.*z*z*t,3.*z*t*t,t*t*t];
                let w=std::array::from_fn::<f64,4,_>(|i|weights[i]*b[i]);
                (*p0*w[0]+*p1*w[1]+*p2*w[2]+*p3*w[3])*(1./w.iter().sum::<f64>())
            }
        }
    }
    let mut probes=Vec::new();
    let mut fits=Vec::new();
    for (e,s) in doc.entities().filter_map(|e|if let EntityType::Spline(s)=e {Some((e,s))}else{None}) {
        let is_fit=s.control_points.is_empty()&&!s.fit_points.is_empty();
        if !is_fit&&s.common.layer!="RATIONAL" {continue;}
        let mut isolate=CadDocument::new();
        if isolate.add_entity(e.clone()).is_err() {continue;}
        let scene=render::compile(&isolate,&render::CompileOptions::default());
        let curves:Vec<_>=scene.strokes.iter().flat_map(|x|x.curves.iter()).collect();
        if curves.is_empty(){continue;}
        let samples=|n:usize| (0..n).map(|k|{
            let t=curves.len() as f64*k as f64/(n-1) as f64;
            let i=(t as usize).min(curves.len()-1);
            pt(at(curves[i],t-i as f64))
        }).collect::<Vec<_>>();
        let h=format!("{:X}",s.common.handle.value());
        if is_fit {
            let endpoints=|c:&Curve, start:bool|match c {
                Curve::Cubic{p0,p1,p2,p3,..}=>Some(if start {[pt(*p0),pt(*p1)]} else {[pt(*p2),pt(*p3)]}),
                Curve::Line{start,end}=>Some([pt(*start),pt(*end)]),
                _=>None,
            };
            let tangents=endpoints(curves[0],true).zip(endpoints(curves[curves.len()-1],false))
                .map(|(a,b)|[a,b]);
            fits.push(json!({"handle":h,"layer":s.common.layer,"samples":samples(1025),"pieces":curves.len(),
                "tangents":tangents,"method":"render::compile"}));
        } else if curves.len()==1 {
            probes.push(json!({"handle":h,"name":s.common.layer,"method":"Renderer-Spline", "shapes":[curve("SPLINE",samples(5),None,false)]}));
        }
    }
    (probes,fits)
}

fn scan(path:&Path,fixture:bool,start:Instant)->Result<Value,String> {
    let dwg=path.extension().is_some_and(|x|x.eq_ignore_ascii_case("dwg"));
    let outcome=if dwg { DwgReader::from_file(path).and_then(|mut r|r.read_with_stats()) }
        else { DxfReader::from_file(path).and_then(|r|r.read_with_stats()) }.map_err(|e|format!("{e:?}"))?;
    let millis=start.elapsed().as_secs_f64()*1000.;
    let mut doc=outcome.document;
    let ownership:HashMap<_,_>=doc.block_records.iter().map(|b|(b.handle,b.name.as_str())).collect();
    let entities:Vec<_>=doc.entities().map(|e|raw(e,ownership.get(&e.common().owner_handle).copied().unwrap_or(""))).collect();
    let blocks:Vec<_>=doc.block_records.iter().map(|b|json!({"name":b.name,"handle":format!("{:X}",b.handle.value()),"base":xyz(b.base_point),
        "owners":b.entity_handles.iter().map(|h|format!("{:X}",h.value())).collect::<Vec<_>>() })).collect();
    let mut probes=Vec::new();
    let mut roots=Vec::new();
    let originals:Vec<_>=doc.model_space_entities().cloned().collect();
    if !fixture {
        for e in &originals {
            let mut shapes=Vec::new();
            let mut trace=Vec::new();
            expand(&mut doc,e,0,&mut shapes,&mut trace);
            roots.push(json!({"handle":format!("{:X}",e.common().handle.value()),"shapes":shapes,"trace":trace}));
        }
    }
    if fixture {
        for e in &originals {
            let name=e.common().layer.as_str();
            if let EntityType::Insert(i)=e {
                let mut shapes=Vec::new();
                expand(&mut doc,e,0,&mut shapes,&mut Vec::new());
                probes.push(json!({"name":name,"method":"Explode","shapes":shapes}));
                if let Some(members)=i.block_entities_from_document(&doc) {
                    let t=i.get_transform();
                    let shapes:Vec<_>=members.iter().cloned().filter_map(|mut e|{e.as_entity_mut().apply_transform(&t);geometry(&e)}).collect();
                    probes.push(json!({"name":name,"method":"ApplyTransform","shapes":shapes}));
                    if name.contains("T_M90")||name.contains("T_M270") {
                        let mut exact=t.matrix;
                        exact.m[0][0]=0.;exact.m[1][1]=0.;
                        let t=Transform::from_matrix(exact);
                        let shapes:Vec<_>=members.into_iter().filter(|e|matches!(e,EntityType::Arc(_)))
                            .filter_map(|mut e|{e.as_entity_mut().apply_transform(&t);geometry(&e)}).collect();
                        probes.push(json!({"name":name,"method":"Exact zero diagonal","shapes":shapes}));
                    }
                }
            } else {
                let mut shapes=Vec::new();
                expand(&mut doc,e,0,&mut shapes,&mut Vec::new());
                if !shapes.is_empty(){ probes.push(json!({"name":name,"method":"Direct","shapes":shapes,"handle":format!("{:X}",e.common().handle.value())})); }
            }
        }
    }
    #[cfg(feature="render-spike")]
    let (render_probes,fit_trials)=render_splines(&doc);
    #[cfg(not(feature="render-spike"))]
    let (render_probes,fit_trials)=(Vec::<Value>::new(),Vec::<Value>::new());
    probes.extend(render_probes);
    Ok(json!({"ok":true,"version":doc.version.as_str(),"units":doc.header.insertion_units,"elapsedMs":millis,
        "entities":entities,"blocks":blocks,"stats":outcome.stats,"notes":doc.notifications,
        "thumbnail":doc.preview,"probes":probes,"roots":roots,"fitTrials":fit_trials}))
}
fn main(){run(scan)}
