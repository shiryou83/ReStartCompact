using System.Globalization;

namespace ReStart.Core;

/// <summary>Evaluates arithmetic typed into the search box without executing code or contacting a service.</summary>
/// <remarks>
/// Supports <c>+ - * / ^</c> (also <c>× ÷</c>), unary signs, parentheses, the constants <c>pi</c> and <c>e</c>, and the functions
/// <c>sqrt abs round floor ceil sin cos tan ln log exp</c>. Both <c>.</c> and <c>,</c> are decimal separators. A query that is only
/// a number or constant is not an expression, so ordinary searches such as "7zip" or "pi" are never answered as calculations.
/// </remarks>
public static class SearchCalculator
{
    private const int MaximumLength = 200;
    private const int MaximumDepth = 40;

    /// <summary>Evaluates a search query as an arithmetic expression.</summary>
    /// <param name="query">Untrusted search text. Null, blank, longer than 200 characters or containing control characters is rejected.</param>
    /// <param name="culture">Culture whose decimal separator formats the result; null uses the invariant culture.</param>
    /// <param name="result">The formatted result with at most 12 significant digits, or an empty string when the query is not a valid expression.</param>
    /// <returns>True only for a well-formed expression containing at least one operator, parenthesis or function whose value is a finite number.</returns>
    public static bool TryEvaluate(string? query, CultureInfo? culture, out string result)
    {
        result = "";
        var text = query?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaximumLength || text.Any(char.IsControl)) return false;
        var parser = new Parser(text);
        if (!parser.TryParse(out var value) || !parser.IsCompound || double.IsNaN(value) || double.IsInfinity(value)) return false;
        result = Format(value, culture ?? CultureInfo.InvariantCulture);
        return true;
    }

    private static string Format(double value, CultureInfo culture)
    {
        var text = value.ToString("G12", culture);
        // G12 switches to exponents from 1E+12; whole numbers below 1e15 read better in full.
        if (Math.Abs(value) < 1e15 && double.Parse(text, culture) is var rounded && rounded == Math.Floor(rounded)) text = rounded.ToString("0", culture);
        return text == "-0" ? "0" : text;
    }

    private ref struct Parser
    {
        private readonly ReadOnlySpan<char> _text;
        private int _position;
        private int _depth;

        /// <summary>True when the text used an operator, parenthesis or function rather than being a lone number or constant.</summary>
        public bool IsCompound { get; private set; }

        public Parser(ReadOnlySpan<char> text) { _text = text; _position = 0; _depth = 0; IsCompound = false; }

        public bool TryParse(out double value)
        {
            value = 0;
            if (!Expression(out value)) return false;
            Skip();
            return _position == _text.Length;
        }

        private void Skip() { while (_position < _text.Length && char.IsWhiteSpace(_text[_position])) _position++; }

        private bool Accept(char c)
        {
            Skip();
            if (_position < _text.Length && _text[_position] == c) { _position++; return true; }
            return false;
        }

        private bool Expression(out double value)
        {
            value = 0;
            if (!Term(out value)) return false;
            while (true)
            {
                if (Accept('+')) { IsCompound = true; if (!Term(out var right)) return false; value += right; }
                else if (Accept('-') || Accept('−')) { IsCompound = true; if (!Term(out var right)) return false; value -= right; }
                else return true;
            }
        }

        private bool Term(out double value)
        {
            value = 0;
            if (!Power(out value)) return false;
            while (true)
            {
                if (Accept('*') || Accept('×') || Accept('·')) { IsCompound = true; if (!Power(out var right)) return false; value *= right; }
                else if (Accept('/') || Accept('÷')) { IsCompound = true; if (!Power(out var right) || right == 0) return false; value /= right; }
                else return true;
            }
        }

        private bool Power(out double value)
        {
            value = 0;
            if (!Unary(out value)) return false;
            if (!Accept('^')) return true;
            IsCompound = true;
            if (++_depth > MaximumDepth) return false;
            var ok = Power(out var exponent); // right associative
            _depth--;
            if (!ok) return false;
            value = Math.Pow(value, exponent);
            return true;
        }

        private bool Unary(out double value)
        {
            value = 0;
            if (Accept('-') || Accept('−')) { if (++_depth > MaximumDepth) return false; var ok = Unary(out value); _depth--; value = -value; return ok; }
            if (Accept('+')) { if (++_depth > MaximumDepth) return false; var ok = Unary(out value); _depth--; return ok; }
            return Primary(out value);
        }

        private bool Primary(out double value)
        {
            value = 0;
            Skip();
            if (_position >= _text.Length) return false;
            var c = _text[_position];
            if (c == '(')
            {
                _position++; IsCompound = true;
                if (++_depth > MaximumDepth) return false;
                var ok = Expression(out value) && Accept(')');
                _depth--;
                return ok;
            }
            if (char.IsAsciiDigit(c) || c is '.' or ',') return Number(out value);
            if (char.IsAsciiLetter(c)) return Name(out value);
            return false;
        }

        private bool Number(out double value)
        {
            value = 0;
            var start = _position;
            var digits = 0;
            var separators = 0;
            while (_position < _text.Length && (char.IsAsciiDigit(_text[_position]) || _text[_position] is '.' or ','))
            {
                if (char.IsAsciiDigit(_text[_position])) digits++; else separators++;
                _position++;
            }
            if (digits == 0 || separators > 1) return false;
            // A letter glued to a number ("7zip", "3d") is a name, not a product.
            if (_position < _text.Length && char.IsLetter(_text[_position])) return false;
            return double.TryParse(_text[start.._position].ToString().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        private bool Name(out double value)
        {
            value = 0;
            var start = _position;
            while (_position < _text.Length && char.IsAsciiLetter(_text[_position])) _position++;
            var name = _text[start.._position].ToString().ToLowerInvariant();
            if (_position < _text.Length && (char.IsAsciiDigit(_text[_position]) || char.IsLetter(_text[_position]))) return false;
            switch (name)
            {
                case "pi": value = Math.PI; return true;
                case "e": value = Math.E; return true;
            }
            var function = name switch
            {
                "sqrt" => (Func<double, double>)Math.Sqrt,
                "abs" => Math.Abs,
                "round" => x => Math.Round(x, MidpointRounding.AwayFromZero),
                "floor" => Math.Floor,
                "ceil" => Math.Ceiling,
                "sin" => Math.Sin,
                "cos" => Math.Cos,
                "tan" => Math.Tan,
                "ln" => Math.Log,
                "log" => Math.Log10,
                "exp" => Math.Exp,
                _ => null
            };
            if (function == null || !Accept('(')) return false;
            IsCompound = true;
            if (++_depth > MaximumDepth) return false;
            var ok = Expression(out var argument) && Accept(')');
            _depth--;
            if (!ok) return false;
            value = function(argument);
            return true;
        }
    }
}
