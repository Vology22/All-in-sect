unit MySeqs;

function MySeqGen1(n: integer): sequence of integer;
begin
  Assert(n >= 1);
  var a1 := 2;
  result := SeqGen(n, a1, a -> (a + 1) * a);
end;


function MySeqGen2(n: integer): sequence of real;
begin
  Assert(n >= 2);
  Result := SeqGen(n,  1.0, 2.0, (a1, a2) -> (a1 + a2) / 2);
end;


function SeqOfYear(b, e: integer): sequence of integer;
begin
  Assert(b < e);
  for var i := b to e do
    yield i;
end;

function GenOddInfinity(start: integer): sequence of integer;
begin
  var i := if start mod 2 <> 0 then start else start + 1;
  while True  do 
  begin
    yield i;
    i += 2;
  end;
end;

function SeqAgg(s: sequence of integer): BigInteger;
begin
  var po: BigInteger := 1;
  Result := s.Aggregate(po, (p, x) -> p * (x mod 10));
end;


function seqskip(s: sequence of integer; a, b: integer): integer;
begin
  result := s.Skip(a).Take(b - 1).Where(x -> x < 0).Sum;
end;

function FirstPositiveEndingD(s: sequence of integer; d: integer): integer;
begin
  result := s.Where(x -> (x > 0) and (x mod 10 = d)).FirstOrDefault;
end;


function FirstPosLastNeg(s: sequence of integer): (integer, integer);
begin
  var firstPos := s.Where(x -> x > 0).First;
  var lastNeg  := s.Where(x -> x < 0).Last;
  result := (firstPos, lastneg);
end;

function minegative(s: sequence of integer): integer;
begin
  result := s.Where(x -> x < 0).DefaultIfEmpty(42).Min;
end;


function DistinctLastDigits(s: sequence of integer): sequence of integer;
begin
  result := s.Where(x -> x > 0).Select(x -> x mod 10).Distinct;
end;


begin

end. 