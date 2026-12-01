use serde_json::{Value,json};
use std::{path::Path, time::Instant};

pub const PARAM: [f64;5] = [0.,0.25,0.5,0.75,1.];
pub type Point = [f64;3];
pub fn p(v: Point)->Value { json!({"x":v[0],"y":v[1],"z":v[2]}) }
pub fn curve(kind:&str, samples:Vec<Point>, axes:Option<(Point,Point,Point)>, closed:bool)->Value {
    let (center,u,v) = axes.map(|(c,u,v)|(p(c),p(u),p(v))).unwrap_or_default();
    json!({"kind":kind,"samples":samples.into_iter().map(p).collect::<Vec<_>>(),
        "center":center,"u":u,"v":v,"closed":closed})
}
pub fn run(scan:impl FnOnce(&Path,bool,Instant)->Result<Value,String>) {
    let args:Vec<_>=std::env::args_os().skip(1).collect();
    if args.len()!=3 { eprintln!("input output real|fixture"); std::process::exit(2); }
    let started=Instant::now();
    let input=Path::new(&args[0]);
    let mut value=match scan(input,args[2]=="fixture",started) {
        Ok(v)=>v,
        Err(e)=>json!({"ok":false,"error":e,"elapsedMs":started.elapsed().as_secs_f64()*1000.}),
    };
    value["file"]=json!(input.file_name().unwrap_or_default().to_string_lossy());
    std::fs::write(&args[1],serde_json::to_vec(&value).expect("serializable report")).expect("write local report");
}
