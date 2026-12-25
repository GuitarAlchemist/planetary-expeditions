// Throwaway adapter. Copied beside the exact pinned IX wavelet.rs for rustc.
#[path = "wavelet.rs"] mod ix_wavelet;
use std::io::{self, BufRead};
fn main() {
    for line in io::stdin().lock().lines() {
        let line = line.expect("line");
        let mut parts=line.split(',');
        let id=parts.next().expect("id");
        let values: Vec<f64>=parts.map(|p|p.parse().expect("number")).collect();
        assert_eq!(values.len(),32); assert!(values.iter().all(|x|x.is_finite()));
        let (approx,details)=ix_wavelet::haar_dwt(&values,5);
        let reconstructed=ix_wavelet::haar_idwt(&approx,&details);
        assert_eq!(reconstructed.len(),values.len());
        assert!(values.iter().zip(&reconstructed).all(|(a,b)|(a-b).abs()<1e-10));
        print!("{}",id);
        for d in details { print!(",{:.17e}",(d.iter().map(|x|x*x).sum::<f64>()/d.len() as f64).sqrt()); }
        println!();
    }
}
