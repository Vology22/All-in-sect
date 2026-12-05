uses MySeqs;
{2.1. [0.25 балла][MySeqs.pas, task-yield.pas] Написать свою функцию, которая генерирует последовательность лет от 𝑏 до 𝑒. Продемонстрируйте ее работу в основной программе.}

begin
var lst_1:= SeqOfYear(2000, 2005).ToArray;
Assert(lst_1.ArrEqual([2000, 2001, 2002, 2003, 2004, 2005]));
var lst_2:= SeqOfYear(1990, 1993).ToArray;
Assert(lst_2.ArrEqual([1990, 1991, 1992, 1993]));
{2.2. [0.25 балла][MySeqs.pas, task-yield.pas] Напишите функцию генерации бесконечной последовательности нечетных чисел, начиная с числа переданного в качестве параметра.

function GenOddInfinity(start: integer): sequence of integer;

Для демонстрации работы функции выделите 7 первых элементов последовательности с помощью метода Take.}

var lst_3:= GenOddInfinity(30).Take(7).ToArray;
Assert(lst_3.ArrEqual([31,33,35,37,39,41,43]));
var lst_4:= GenOddInfinity(51).Take(7).ToArray;
Assert(lst_4.ArrEqual([51,53,55,57,59,61,63]));
end.