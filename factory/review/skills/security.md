# Review skill: security

- Input from a user, a file or the network reaches SQL, a shell, a path or HTML without being checked or encoded.
- Secrets, tokens or passwords in code, logs, exception messages or test data.
- A check of who may do something is removed, skipped or only done in the UI.
- Deserialising untrusted data into arbitrary types; following symbolic links or `..` out of a folder.
- Cryptography written by hand, or a weak or fixed key, salt or random source.
