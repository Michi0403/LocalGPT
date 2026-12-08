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
        .echo_output(false)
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
    let mut args = std::env::args_os().skip(1);
    let image = PathBuf::from(args.next().ok_or("expected Python image")?);
    let mode = args.next().ok_or("expected fixture directory or --observe")?;
    if mode == "--observe" {
        let source = PathBuf::from(args.next().ok_or("expected Python source file")?);
        if args.next().is_some() || !source.is_file() || !image.is_file() {
            return Err("expected one source file and an installed guest image".into());
        }
        let (outcome, _, _) = execute(&image, source, 4096);
        println!("{outcome:?}");
        return Ok(());
    }
    if args.next().is_some() {
        return Err("expected one fixture directory".into());
    }
    let fixtures = PathBuf::from(mode);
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
