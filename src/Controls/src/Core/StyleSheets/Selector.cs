#nullable disable
using System;
using System.Diagnostics;

namespace Microsoft.Maui.Controls.StyleSheets
{
	abstract class Selector
	{
		Selector()
		{
		}

		public static Selector Parse(CssReader reader, char stopChar = '\0')
		{
			var remaining = 0;
			return Parse(reader, stopChar, enhanced: false, nesting: 0, ref remaining);
		}

		/// <summary>
		/// Parses a selector with the enhanced CSS grammar (<c>MauiEnhancedCssEnabled</c>): pseudo-classes and attribute selectors.
		/// Unlike <see cref="Parse(CssReader, char)"/>, an unsupported or malformed selector returns <see cref="Invalid"/> instead of throwing.
		/// </summary>
		internal static Selector ParseEnhanced(string selector)
		{
			if (string.IsNullOrWhiteSpace(selector) || selector.IndexOf("\0", StringComparison.Ordinal) >= 0)
				return Invalid;
			try
			{
				using var reader = new CssReader(new System.IO.StringReader(selector));
				var remaining = MaxEnhancedSelectorSteps;
				var result = Parse(reader, '\0', enhanced: true, nesting: 0, ref remaining);
				return reader.Peek() == -1 ? result : Invalid;
			}
			catch (Exception)
			{
				return Invalid;
			}
		}

		const int MaxNegationNesting = 32;
		// All recursive visitors are bounded by the number of parser steps, including inside :not().
		internal const int MaxEnhancedSelectorSteps = 256;

		static Selector Parse(CssReader reader, char stopChar, bool enhanced, int nesting, ref int remaining)
		{
			Selector root = All, workingRoot = All;
			Operator workingRootParent = null;
			Action<Operator, Selector> setCurrentSelector = (op, sel) => SetCurrentSelector(ref root, ref workingRoot, ref workingRootParent, op, sel);

			// In the enhanced grammar, every combinator must sit between two compound selectors.
			var expectsCompound = true;
			int p;
			reader.SkipWhiteSpaces();
			while ((p = reader.Peek()) > 0)
			{
				if (enhanced && p != stopChar && remaining-- == 0)
					return Invalid;
				switch (unchecked((char)p))
				{
					case '*':
						expectsCompound = false;
						setCurrentSelector(new And(), All);
						reader.Read();
						break;
					case '.':
						reader.Read();
						var className = reader.ReadIdent();
						if (className == null)
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), new Class(className));
						break;
					case '#':
						reader.Read();
						var id = reader.ReadName();
						if (id == null || (enhanced && id.Length == 0))
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), new Id(id));
						break;
					case '[' when enhanced:
#if !__SOURCEGEN__
						if (!(RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled))
							return Invalid;
#endif
						reader.Read();
						var attribute = ParseAttribute(reader);
						if (attribute == null)
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), attribute);
						break;
					case '[':
						throw new NotImplementedException("Attributes not implemented");
					case ':' when enhanced:
#if !__SOURCEGEN__
						if (!(RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled))
							return Invalid;
#endif
						reader.Read();
						var pseudoClass = ParsePseudoClass(reader, nesting, ref remaining);
						if (pseudoClass == null)
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), pseudoClass);
						break;
					case ',':
						reader.Read();
						if (enhanced && expectsCompound)
							return Invalid;
						expectsCompound = true;
						setCurrentSelector(new Or(), All);
						reader.SkipWhiteSpaces();
						break;
					case '+':
						reader.Read();
						if (enhanced && expectsCompound)
							return Invalid;
						expectsCompound = true;
						setCurrentSelector(new Adjacent(), All);
						reader.SkipWhiteSpaces();
						break;
					case '~':
						reader.Read();
						if (enhanced && expectsCompound)
							return Invalid;
						expectsCompound = true;
						setCurrentSelector(new Sibling(), All);
						reader.SkipWhiteSpaces();
						break;
					case '>':
						reader.Read();
						if (enhanced && expectsCompound)
							return Invalid;
						expectsCompound = true;
						setCurrentSelector(new Child(), All);
						reader.SkipWhiteSpaces();
						break;
					case '^':               //not in CSS spec
						reader.Read();
						var element = reader.ReadIdent();
						if (element == null)
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), new Base(element));
						break;
					case ' ':
					case '\t':
					case '\n':
					case '\r':
					case '\f':
						reader.Read();
						bool processWs = false;
						while ((p = reader.Peek()) > 0)
						{
							var c = unchecked((char)p);
							if (char.IsWhiteSpace(c))
							{
								reader.Read();
								continue;
							}
							processWs = (c != '+'
										&& c != '>'
										&& c != ','
										&& c != '~'
										&& c != stopChar);
							break;
						}
						if (!processWs)
							break;
						if (enhanced && expectsCompound)
							return Invalid;
						expectsCompound = true;
						setCurrentSelector(new Descendent(), All);
						reader.SkipWhiteSpaces();
						break;
					default:
						if (unchecked((char)p) == stopChar)
							return enhanced && expectsCompound ? Invalid : root;

						var elementName = reader.ReadIdent();
						if (elementName == null)
							return Invalid;
						expectsCompound = false;
						setCurrentSelector(new And(), new Element(elementName));
						break;
				}
			}
			return enhanced && expectsCompound ? Invalid : root;
		}

		static Selector ParsePseudoClass(CssReader reader, int nesting, ref int remaining)
		{
			if (reader.Peek() == ':')
				return null;
			var name = reader.ReadIdent();
			switch (name.ToLowerInvariant())
			{
				case "root":
					return new Root();
				case "first-child":
					return new FirstChild();
				case "last-child":
					return new LastChild();
				case "hover":
					return new State(CssPseudoClass.Hover);
				case "focus":
					return new State(CssPseudoClass.Focus);
				case "disabled":
					return new State(CssPseudoClass.Disabled);
				case "enabled":
					return new State(CssPseudoClass.Enabled);
				case "not":
					if (nesting >= MaxNegationNesting || reader.Peek() != '(')
						return null;
					reader.Read();
					var inner = Parse(reader, ')', enhanced: true, nesting + 1, ref remaining);
					if (inner == Invalid || reader.Peek() != ')')
						return null;
					reader.Read();
					return new Not(inner);
				default:
					return null;
			}
		}

		static Selector ParseAttribute(CssReader reader)
		{
			reader.SkipWhiteSpaces();
			var name = reader.ReadIdent().ToLowerInvariant();
			reader.SkipWhiteSpaces();
			var matchesWord = false;
			if (reader.Peek() == '~')
			{
				reader.Read();
				matchesWord = true;
			}
			if (reader.Read() != '=')
				return null;
			reader.SkipWhiteSpaces();
			string value;
			var quote = reader.Peek();
			if (quote == '"' || quote == '\'')
			{
				reader.Read();
				value = reader.ReadQuotedValue((char)quote);
				if (value == null)
					return null;
			}
			else
				value = reader.ReadName();
			reader.SkipWhiteSpaces();
			if (reader.Read() != ']' || value.Length == 0)
				return null;

			return name switch
			{
				"class" => new ClassAttribute(value, matchesWord),
				"id" when !matchesWord => new IdAttribute(value),
				_ => null,
			};
		}

		static void SetCurrentSelector(ref Selector root, ref Selector workingRoot, ref Operator workingRootParent, Operator op, Selector sel)
		{
			var updateRoot = root == workingRoot;

			op.Left = workingRoot;
			op.Right = sel;
			workingRoot = op;
			if (workingRootParent != null)
				workingRootParent.Right = workingRoot;

			if (updateRoot)
				root = workingRoot;

			if (workingRoot is Or)
			{
				workingRootParent = (Operator)workingRoot;
				workingRoot = sel;
			}
		}

		public abstract bool Matches(IStyleSelectable styleable);

		internal static Selector Invalid = new Generic(s => false);
		internal static Selector All = new Generic(s => true);

		abstract class UnarySelector : Selector
		{
		}

		/// <summary>Lists the alternatives of a selector list (<c>a, b</c>), so each one gets its own specificity.</summary>
		internal static void AddAlternatives(Selector selector, System.Collections.Generic.List<Selector> alternatives)
		{
			if (selector is Or or)
			{
				AddAlternatives(or.Left, alternatives);
				AddAlternatives(or.Right, alternatives);
			}
			else
				alternatives.Add(selector);
		}

		/// <summary>Whether the selector uses <c>:hover</c>, <c>:focus</c>, <c>:enabled</c> or <c>:disabled</c>.</summary>
		internal bool UsesStatePseudoClasses => Any(s => s is State);

		internal bool UsesHover => Any(s => s is State { PseudoClass: CssPseudoClass.Hover });

		// Either side of a combinator can supply hover state. Use type constraints to avoid
		// installing a gesture manager on unrelated views without depending on current state.
		internal bool CanTrackHover(IStyleSelectable element)
			=> CanTrackSubjectHover(element) || CanTrackRelatedHover(element, ancestorsOnly: false);

		internal bool CanTrackAncestorHover(IStyleSelectable element)
			=> CanTrackRelatedHover(element, ancestorsOnly: true);

		bool CanTrackSubjectHover(IStyleSelectable element) => MatchesType(element) && SubjectUsesHover(element);

		bool SubjectUsesHover(IStyleSelectable element) => this switch
		{
			State { PseudoClass: CssPseudoClass.Hover } => true,
			And and => and.Left.SubjectUsesHover(element) || and.Right.SubjectUsesHover(element),
			Or or => or.Left.CanTrackSubjectHover(element) || or.Right.CanTrackSubjectHover(element),
			Not not => not.Inner.CanTrackSubjectHover(element),
			Child or Descendent or Adjacent or Sibling => ((Operator)this).Right.SubjectUsesHover(element),
			_ => false,
		};

		bool CanTrackRelatedHover(IStyleSelectable element, bool ancestorsOnly) => this switch
		{
			And and => and.Left.CanTrackRelatedHover(element, ancestorsOnly) || and.Right.CanTrackRelatedHover(element, ancestorsOnly),
			Child or Descendent => ((Operator)this).Left.CanTrackHover(element) || ((Operator)this).Right.CanTrackRelatedHover(element, ancestorsOnly),
			Adjacent or Sibling => ancestorsOnly
				? ((Operator)this).Left.CanTrackAncestorHover(element) || ((Operator)this).Right.CanTrackAncestorHover(element)
				: ((Operator)this).Left.CanTrackHover(element) || ((Operator)this).Right.CanTrackRelatedHover(element, ancestorsOnly),
			Or or => or.Left.CanTrackRelatedHover(element, ancestorsOnly) || or.Right.CanTrackRelatedHover(element, ancestorsOnly),
			Not not => not.Inner.CanTrackRelatedHover(element, ancestorsOnly),
			_ => false,
		};

		bool MatchesType(IStyleSelectable element) => this switch
		{
			And and => and.Left.MatchesType(element) && and.Right.MatchesType(element),
			Child or Descendent or Adjacent or Sibling => ((Operator)this).Right.MatchesType(element),
			Element or Base => Matches(element),
			_ => true,
		};

		/// <summary>Whether the selector uses <c>:first-child</c>, <c>:last-child</c>, <c>+</c> or <c>~</c>, which depend on siblings.</summary>
		internal bool UsesSiblings => Any(s => s is FirstChild or LastChild or Adjacent or Sibling);

		bool Any(Func<Selector, bool> predicate)
			=> predicate(this)
			|| (this is Operator op && (op.Left.Any(predicate) || op.Right.Any(predicate)))
			|| (this is Not not && not.Inner.Any(predicate));

		abstract class Operator : Selector
		{
			public Selector Left { get; set; } = Invalid;
			public Selector Right { get; set; } = Invalid;
		}

		sealed class Generic : UnarySelector
		{
			readonly Func<IStyleSelectable, bool> func;
			public Generic(Func<IStyleSelectable, bool> func)
			{
				this.func = func;
			}

			public override bool Matches(IStyleSelectable styleable) => func(styleable);
		}

		sealed class Class : UnarySelector
		{
			public Class(string className)
			{
				ClassName = className;
			}

			public string ClassName { get; }
			public override bool Matches(IStyleSelectable styleable)
				=> styleable.Classes != null && styleable.Classes.Contains(ClassName);
		}

		sealed class Id : UnarySelector
		{
			public Id(string id)
			{
				IdName = id;
			}

			public string IdName { get; }
			public override bool Matches(IStyleSelectable styleable) => styleable.Id == IdName;
		}

		sealed class Or : Operator
		{
			public override bool Matches(IStyleSelectable styleable) => Right.Matches(styleable) || Left.Matches(styleable);
		}

		sealed class And : Operator
		{
			public override bool Matches(IStyleSelectable styleable) => Right.Matches(styleable) && Left.Matches(styleable);
		}

		sealed class Element : UnarySelector
		{
			public Element(string elementName)
			{
				ElementName = elementName;
			}

			public string ElementName { get; }
			public override bool Matches(IStyleSelectable styleable) =>
				string.Equals(styleable.NameAndBases[0], ElementName, StringComparison.OrdinalIgnoreCase);
		}

		sealed class Base : UnarySelector
		{
			public Base(string elementName)
			{
				ElementName = elementName;
			}

			public string ElementName { get; }
			public override bool Matches(IStyleSelectable styleable)
			{
				for (var i = 0; i < styleable.NameAndBases.Length; i++)
					if (string.Equals(styleable.NameAndBases[i], ElementName, StringComparison.OrdinalIgnoreCase))
						return true;
				return false;
			}
		}

		sealed class Root : UnarySelector
		{
			public override bool Matches(IStyleSelectable styleable) => styleable.IsCssRoot;
		}

		sealed class FirstChild : UnarySelector
		{
			public override bool Matches(IStyleSelectable styleable)
			{
				if (styleable.Parent == null)
					return false;
				foreach (var child in styleable.Parent.Children)
					return child == styleable;
				return false;
			}
		}

		sealed class LastChild : UnarySelector
		{
			public override bool Matches(IStyleSelectable styleable)
			{
				if (styleable.Parent == null)
					return false;
				IStyleSelectable last = null;
				foreach (var child in styleable.Parent.Children)
					last = child;
				return last == styleable;
			}
		}

		sealed class State : UnarySelector
		{
			public State(CssPseudoClass pseudoClass) => PseudoClass = pseudoClass;

			public CssPseudoClass PseudoClass { get; }
			public override bool Matches(IStyleSelectable styleable) => styleable.IsInState(PseudoClass);
		}

		sealed class Not : UnarySelector
		{
			public Not(Selector inner) => Inner = inner;

			public Selector Inner { get; }
			public override bool Matches(IStyleSelectable styleable) => !Inner.Matches(styleable);
		}

		sealed class ClassAttribute : UnarySelector
		{
			readonly string _value;
			readonly bool _matchesWord;

			public ClassAttribute(string value, bool matchesWord)
			{
				_value = value;
				_matchesWord = matchesWord;
			}

			public override bool Matches(IStyleSelectable styleable)
				=> styleable.Classes is { } classes && (_matchesWord
					? classes.Contains(_value)
					: string.Equals(string.Join(" ", classes), _value, StringComparison.Ordinal));
		}

		sealed class IdAttribute : UnarySelector
		{
			readonly string _value;

			public IdAttribute(string value) => _value = value;

			public override bool Matches(IStyleSelectable styleable) => styleable.Id == _value;
		}

		sealed class Child : Operator
		{
			public override bool Matches(IStyleSelectable styleable) =>
				Right.Matches(styleable) && styleable.Parent != null && Left.Matches(styleable.Parent);
		}

		sealed class Descendent : Operator
		{
			public override bool Matches(IStyleSelectable styleable)
			{
				if (!Right.Matches(styleable))
					return false;
				var parent = styleable.Parent;
				while (parent != null)
				{
					if (Left.Matches(parent))
						return true;
					parent = parent.Parent;
				}
				return false;
			}
		}

		sealed class Adjacent : Operator
		{
			public override bool Matches(IStyleSelectable styleable)
			{
				if (!Right.Matches(styleable))
					return false;
				if (styleable.Parent == null)
					return false;

				IStyleSelectable prev = null;
				foreach (var elem in styleable.Parent.Children)
				{
					if (elem == styleable && prev != null)
						return Left.Matches(prev);
					prev = elem;
				}
				return false;
				//var index = styleable.Parent.Children.IndexOf(styleable);
				//if (index == 0)
				//	return false;
				//var adjacent = styleable.Parent.Children[index - 1];
				//return Left.Matches(adjacent);
			}
		}

		sealed class Sibling : Operator
		{
			public override bool Matches(IStyleSelectable styleable)
			{
				if (!Right.Matches(styleable))
					return false;
				if (styleable.Parent == null)
					return false;

				int selfIndex = 0;
				bool foundSelfInParent = false;
				foreach (var elem in styleable.Parent.Children)
				{
					if (elem == styleable)
					{
						foundSelfInParent = true;
						break;
					}
					++selfIndex;
				}

				if (!foundSelfInParent)
					return false;

				int index = 0;
				foreach (var elem in styleable.Parent.Children)
				{
					if (index >= selfIndex)
						return false;
					if (Left.Matches(elem))
						return true;
					++index;
				}

				return false;

				//var index = styleable.Parent.Children.IndexOf(styleable);
				//if (index == 0)
				//	return false;
				//int siblingIndex = -1;
				//for (var i = 0; i < index; i++)
				//	if (Left.Matches(styleable.Parent.Children[i])) {
				//		siblingIndex = i;
				//		break;
				//	}
				//return siblingIndex != -1;
			}
		}

		[DebuggerDisplay("{id} - {class} = {type}")]
		public struct SelectorSpecificity
		{
			int id;
			int @class;
			int type;

			public int Id { get => id; }
			public int Class { get => @class; }
			public int Type { get => type; }

			public static SelectorSpecificity FromSelector(Selector selector)
			{
				switch (selector)
				{
					case Selector.Class c:
						return new SelectorSpecificity { @class = 1 };
					case Selector.Id i:
						return new SelectorSpecificity { id = 1 };
					case Selector.Element e:
						return new SelectorSpecificity { type = 1 };
					case Selector.Base b:
						return new SelectorSpecificity { type = 1 };
					case Selector.Root or Selector.FirstChild or Selector.LastChild or Selector.State
						or Selector.ClassAttribute or Selector.IdAttribute:
						return new SelectorSpecificity { @class = 1 };
					case Selector.Not n:
						var alternatives = new System.Collections.Generic.List<Selector>();
						AddAlternatives(n.Inner, alternatives);
						var max = default(SelectorSpecificity);
						foreach (var alternative in alternatives)
						{
							var specificity = FromSelector(alternative);
							if (specificity.CompareTo(max) > 0)
								max = specificity;
						}
						return max;
					case Selector.And a:
						return FromSelector(a.Left) + FromSelector(a.Right);
					case Selector.Or o:
						return FromSelector(o.Left) + FromSelector(o.Right);
					case Selector.Child c:
						return FromSelector(c.Left) + FromSelector(c.Right);
					case Selector.Descendent d:
						return FromSelector(d.Left) + FromSelector(d.Right);
					case Selector.Adjacent a:
						return FromSelector(a.Left) + FromSelector(a.Right);
					case Selector.Sibling s:
						return FromSelector(s.Left) + FromSelector(s.Right);
					default:
						return default;
				}
			}

			public static SelectorSpecificity operator +(SelectorSpecificity left, SelectorSpecificity right)
			{
				return new SelectorSpecificity
				{
					id = left.id + right.id,
					@class = left.@class + right.@class,
					type = left.type + right.type
				};
			}
			public int CompareTo(SelectorSpecificity other)
				=> id != other.id ? id.CompareTo(other.id)
				: @class != other.@class ? @class.CompareTo(other.@class)
				: type.CompareTo(other.type);

			public SelectorSpecificity Add(SelectorSpecificity other)
			{
				return new SelectorSpecificity
				{
					id = id + other.id,
					@class = @class + other.@class,
					type = type + other.type
				};
			}
		}
	}
}
