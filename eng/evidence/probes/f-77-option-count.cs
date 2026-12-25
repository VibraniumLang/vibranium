Option<int> o = Some(1, 2);
WriteLine(o.UnwrapOr());
WriteLine(o.Unwrap(1));
