using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using Mdk;

internal static class Program
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static int Main(string[] args)
    {
        Console.InputEncoding = OperatingSystem.IsWindows() && !Console.IsInputRedirected
            ? Encoding.Unicode
            : Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length != 1)
        {
            Console.WriteLine("Задания: quadratic | occurrences | array | polybius | triangle | age | variants | queue");
            return 0;
        }
        try
        {
            switch (args[0])
            {
                case "quadratic": Quadratic(); break;
                case "occurrences": Occurrences(); break;
                case "array": ArrayTask(); break;
                case "polybius": Cipher(); break;
                case "triangle": Console.WriteLine(Algorithms.Triangle(Number(Read("Сторона a")), Number(Read("Сторона b")), Number(Read("Сторона c")))); break;
                case "age": Age(); break;
                case "variants": RunVariants(); break;
                case "queue": QueueTask(); break;
                default: Console.Error.WriteLine("Неизвестное задание."); return 2;
            }
            return 0;
        }
        catch (Exception error) when (error is ArgumentException || error is FormatException ||
            error is IOException || error is UnauthorizedAccessException || error is ArithmeticException)
        {
            Console.Error.WriteLine(args[0] + " — " + error.Message);
            return 1;
        }
    }

    private static void Quadratic()
    {
        Equation equation = Algorithms.Solve(Number(Read("a")), Number(Read("b")), Number(Read("c")));
        switch (equation.Kind)
        {
            case EquationKind.TwoRoots: Console.WriteLine("x1 = {0}; x2 = {1}", Display(equation.First), Display(equation.Second)); break;
            case EquationKind.DoubleRoot: Console.WriteLine("Двойной корень x = " + Display(equation.First)); break;
            case EquationKind.NoRealRoots: Console.WriteLine("Действительных корней нет."); break;
            case EquationKind.Linear: Console.WriteLine("Уравнение линейное: x = " + Display(equation.First)); break;
            case EquationKind.Impossible: Console.WriteLine("Уравнение не имеет решений."); break;
            case EquationKind.Identity: Console.WriteLine("Бесконечно много решений."); break;
        }
    }

    private static void Occurrences()
    {
        string text = Read("Строка");
        string pattern = Read("Подстрока");
        Console.WriteLine("Количество вхождений: " + Algorithms.CountOccurrences(text, pattern));
    }

    private static void ArrayTask()
    {
        int size = Integer(Read("Число элементов"));
        string seed = Read("Зерно генератора или Enter");
        var values = Algorithms.Generate(size, seed.Length == 0 ? new Random() : new Random(Integer(seed)));
        var positives = Algorithms.Positives(values);
        Console.WriteLine("Массив: " + string.Join(", ", values.Select(Display)));
        Console.WriteLine("Положительные: " + (positives.Length == 0 ? "нет" : string.Join(", ", positives.Select(Display))));
    }

    private static void Cipher()
    {
        string mode = Read("Команда write или read").Trim().ToLowerInvariant();
        string path = Read("Путь к файлу");
        if (mode == "write")
        {
            Polybius.Write(path, Read("Латинский текст"));
            Console.WriteLine("Записано: " + File.ReadAllText(path, Encoding.UTF8));
        }
        else if (mode == "read")
        {
            Console.WriteLine("Текст: " + Polybius.Read(path));
        }
        else
        {
            throw new FormatException("Неизвестная команда.");
        }
    }

    private static void Age()
    {
        string mode = Read("Команда age или year").Trim().ToLowerInvariant();
        if (mode == "age")
            Console.WriteLine("Возраст: " + Algorithms.Age(Integer(Read("Возраст"))));
        else if (mode == "year")
            Console.WriteLine("Возраст по годам: " + Algorithms.AgeFromYear(Integer(Read("Год рождения")), DateTime.Today.Year));
        else
            throw new FormatException("Неизвестная команда.");
    }

    private static void RunVariants()
    {
        while (true)
        {
            Console.WriteLine("Варианты 1–5, q — выход");
            string choice = Console.ReadLine();
            if (choice == null || choice.Trim().Equals("q", StringComparison.OrdinalIgnoreCase)) return;
            CancellationTokenSource cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler handler = (sender, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
            string name = "Выбор варианта";
            Console.CancelKeyPress += handler;
            try
            {
                int variant = Integer(choice);
                if (variant < 1 || variant > Variants.Formulas.Length)
                    throw new FormatException("Номер варианта от 1 до 5.");
                name = Variants.Formulas[variant - 1];
                Console.WriteLine(name);
                double r1 = Number(Read("R1"));
                double r2 = Number(Read("R2"));
                double real = Number(Read("R3, действительная часть"));
                double imaginary = Number(Read("R3, мнимая часть"));
                Complex result = Variants.Evaluate(variant, r1, r2, new Complex(real, imaginary), cancellation.Token);
                string value = result.Imaginary == 0 ? Display(result.Real) :
                    Display(result.Real) + (result.Imaginary < 0 ? " - " : " + ") + Display(Math.Abs(result.Imaginary)) + "i";
                Console.WriteLine("{0} [R1={1}, R2={2}, R3=({3}; {4})] = {5}",
                    name, Display(r1), Display(r2), Display(real), Display(imaginary), value);
            }
            catch (EndOfStreamException) { return; }
            catch (OperationCanceledException) { Console.Error.WriteLine(name + " — вычисление прервано."); }
            catch (FormatException error) { Console.Error.WriteLine(name + " — " + error.Message); }
            catch (ArgumentOutOfRangeException error) { Console.Error.WriteLine(name + " — " + error.Message); }
            catch (ArithmeticException error) { Console.Error.WriteLine(name + " — " + error.Message); }
            finally
            {
                Console.CancelKeyPress -= handler;
                cancellation.Dispose();
                Console.WriteLine("Цикл завершён.");
            }
        }
    }

    private static void QueueTask()
    {
        var queue = new StringQueue(2);
        queue.Enqueue("Альфа");
        queue.Enqueue("Бета");
        try { queue.Enqueue("Гамма"); }
        catch (InvalidOperationException error) { Console.Error.WriteLine(error.Message); }
        Console.WriteLine("Удаление: " + queue.Dequeue() + ", " + queue.Dequeue());
        try { queue.Dequeue(); }
        catch (InvalidOperationException error) { Console.Error.WriteLine(error.Message); }
        try
        {
            // Имитируем отказ аллокатора без расходования памяти компьютера.
            new StringQueue(2, length => { throw new OutOfMemoryException("Имитирован отказ выделения памяти."); });
        }
        catch (OutOfMemoryException error) { Console.Error.WriteLine(error.Message); }
    }

    private static string Read(string label)
    {
        Console.Write(label + ": ");
        string value = Console.ReadLine();
        if (value == null) throw new EndOfStreamException("Ввод завершён.");
        return value;
    }

    private static int Integer(string text)
    {
        int value;
        if (!int.TryParse(text, NumberStyles.Integer, Culture, out value))
            throw new FormatException("Введите целое число.");
        return value;
    }

    private static double Number(string text)
    {
        double value;
        if (!double.TryParse(text.Replace(',', '.'), NumberStyles.Float, Culture, out value) || !Algorithms.Finite(value))
            throw new FormatException("Введите конечное вещественное число.");
        return value;
    }

    private static string Display(double value)
    {
        return value.ToString("G15", Culture);
    }
}
