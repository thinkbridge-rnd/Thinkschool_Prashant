public class Calculator
{
    public int Add(int a, int b)
    {
        return a + b;
    }

    private int Subtract(int a, int b)
    {
        return a - b;
    }

    protected int Multiply(int a, int b)
    {
        return a * b;
    }
}

 class CalculatorData : Calculator
{
    private readonly int _firstNumber = 6;
    private readonly int _secondNumber = 3;

    public void ShowResults()
    {
        Console.WriteLine($"Add: {Add(_firstNumber, _secondNumber)}");
        Console.WriteLine($"Subtract: {Subtract(_firstNumber, _secondNumber)}");
        Console.WriteLine($"Multiply: {Multiply(_firstNumber, _secondNumber)}");
    }
}

