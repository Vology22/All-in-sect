uses MySeqs;
{1.1. [0.25 балла][MySeqs.pas, task-seqgen.pas] (SeqGen) Создайте последовательность из 𝑁 чисел, заданных итерационным процессом: 𝑎1 =2,𝑎𝑘 =(𝑎𝑘−1 +1) ⋅𝑎𝑘−1,𝑘 =2,3,…}
begin
  var lst_1 :=  MySeqGen1(1).ToArray;
  var lst_2:= MySeqGen1(2).ToArray;
  var lst_3:= MySeqGen1(3).ToArray
   Assert(lst_1.ArrEqual([2]));
   Assert(lst_2.ArrEqual([2,6]));
   Assert(lst_3.ArrEqual([2,6, 42]));
{1.2. [0.25 балла][MySeqs[6].pas, task-seqgen.pas] (SeqGen) Создайте последовательность из 𝑁 чисел, заданных итерационным процессом: 𝑎1 =1,𝑎2 =2,𝑎𝑘 =(𝑎𝑘−1 +𝑎𝑘−2)/2,𝑘 =3,4,…}
var lst_3 :=  MySeqGen2(5).ToArray;
  Assert(lst_3.ArrEqual([1,2,1.5,1.75,1.625]))
   

end.