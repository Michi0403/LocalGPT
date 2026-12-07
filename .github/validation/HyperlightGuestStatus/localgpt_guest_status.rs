use hyperlight_unikraft::{Error, Exec, SandboxBuilder};
use std::path::{Path, PathBuf};

#[derive(Debug, PartialEq, Eq)]
enum Outcome {
    Completed,
    GuestFailed(i32),
    InfrastructureFailed,
}

fn execute(image: &Path, source: PathBuf, max_output: usize) -> (Outcome, String, u64) {
    let vm = SandboxBuilder::from_initrd(image)
        .scratch_mb(256)
        .output_limit(max_output)
        .boot();
    let Ok(mut vm) = vm else {
        return (Outcome::InfrastructureFailed, String::new(), 0);
    };
    let outcome = match vm.run(Exec::File(source)) {
        Ok(()) => Outcome::Completed,
        Err(Error::CallFailed { status }) if (1..=255).contains(&status) => {
            Outcome::GuestFailed(status)
        }
        Err(_) => Outcome::InfrastructureFailed,
    };
    let captured = vm.take_output();
    (outcome, captured.text, captured.omitted)
}

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let image = PathBuf::from(std::env::args_os().nth(1).ok_or("expected Python image")?);
    let fixtures = PathBuf::from(std::env::args_os().nth(2).ok_or("expected fixture directory")?);
    std::fs::create_dir_all(&fixtures)?;
    let cases = [
        ("exact", "print(42)\n", Outcome::Completed),
        ("wrong", "print(24)\n", Outcome::Completed),
        ("exception", "print(42)\n1 + 'a'\n", Outcome::GuestFailed(1)),
        (
            "guest-text",
            "import sys\nprint('InfrastructureFailed', file=sys.stderr)\nraise SystemExit(1)\n",
            Outcome::GuestFailed(1),
        ),
    ];
    for (name, body, expected) in cases {
        let source = fixtures.join(format!("{name}.py"));
        std::fs::write(&source, body)?;
        let (actual, output, omitted) = execute(&image, source, 4096);
        assert_eq!(actual, expected, "{name}");
        assert_eq!(omitted, 0, "{name}");
        match name {
            "exact" => assert_eq!(output.trim_end(), "42"),
            "wrong" => assert_eq!(output.trim_end(), "24"),
            _ => {}
        }
        println!("{name}: {actual:?}");
    }
    let source = fixtures.join("truncated.py");
    std::fs::write(&source, "print('a' * 8192)\n")?;
    let (actual, _, omitted) = execute(&image, source.clone(), 32);
    assert_eq!(actual, Outcome::Completed);
    assert!(omitted > 0);
    println!("output limit: completion with {omitted} omitted bytes");
    let (actual, _, _) = execute(&fixtures.join("unavailable.cpio"), source, 32);
    assert_eq!(actual, Outcome::InfrastructureFailed);
    println!("missing initrd: {actual:?}");
    Ok(())
}
